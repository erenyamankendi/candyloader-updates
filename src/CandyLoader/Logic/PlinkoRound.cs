#nullable enable
using System;

namespace CandyLoader.Logic;

/// <summary>
/// Settle the signed net result once on receipt. Landing completes the animation only.
/// Main thread only. No dependencies on the game.
/// </summary>
public sealed class PlinkoRound
{
    /// <summary>How long the ball takes from the top to its slot. Not shorter than the host's cooldown.</summary>
    public const double FallSeconds = 3.0;
    public const double LaunchGapSeconds = .18;
    public static double Duration(int count) => FallSeconds + (count - 1) * LaunchGapSeconds;

    /// <summary>Normalized batch time to local time. Negative before release, one once landed.</summary>
    public static double BallProgress(double progress, int index, int count)
    {
        if ((uint)index >= (uint)count || count <= 0) throw new ArgumentOutOfRangeException(nameof(index));
        if (progress >= 1) return 1;
        double elapsed = progress * Duration(count) - index * LaunchGapSeconds;
        if (elapsed >= FallSeconds - 1e-12) return 1;
        return Math.Abs(elapsed) < 1e-12 ? 0 : elapsed / FallSeconds;
    }
    /// <summary>How long a drop waits for its result before the board gives up on it.</summary>
    public const double WaitSeconds = 8.0;

    private const double Bounce = 0.4; // how far a ball hops up off a peg, in rows

    public enum Phase { Idle, Waiting, Falling }

    private double _since; // when the wait or the fall started

    public Phase State { get; private set; } = Phase.Idle;

    /// <summary>Unique to this drop, including across reconnects and retries at the same stake.</summary>
    public Guid RoundId { get; private set; }

    /// <summary>The bet of the drop that is waiting or falling; the last one while idle.</summary>
    public int Bet { get; private set; }
    public int Count { get; private set; } = 1;
    public int TotalBet => Bet * Count;

    /// <summary>The ball that is falling, or the last one that landed. Null before the first and after an abort.</summary>
    public PlinkoNet.Result? Result { get; private set; }

    /// <summary>True while the last ball lies in its slot and no new one was asked for.</summary>
    public bool Landed => State == Phase.Idle && Result != null;

    /// <summary>Idle to Waiting. False while a ball is waiting or falling, or for a bet below 1.</summary>
    public bool TryStart(int bet, double now) => TryStart(bet, now, 1);

    public bool TryStart(int bet, double now, int count)
    {
        if (State != Phase.Idle || !PlinkoNet.ValidStake(bet, count)) return false;
        RoundId = Guid.NewGuid();
        State = Phase.Waiting;
        Bet = bet;
        Count = count;
        Result = null;
        _since = now;
        return true;
    }

    /// <summary>
    /// Waiting to Falling. True exactly once per drop. A result nobody asked
    /// for, one for another bet, or one whose path, slot and win do not hang together is refused.
    /// </summary>
    public bool Accept(PlinkoNet.Result result, double now)
    {
        // Network messages run before the board's per-frame timeout check.
        if (State != Phase.Waiting || WaitExpired(now) || result == null ||
            result.RoundId != RoundId || result.Bet != Bet || result.Count != Count || !result.Consistent) return false;
        State = Phase.Falling;
        Result = result;
        _since = now;
        return true;
    }

    public enum Settlement { Ignored, Applied, InsufficientFunds, Unavailable }

    /// <summary>Recheck the full stake before posting a single balance change.
    /// End the round on failure. No later callback can post a second payment.</summary>
    public Settlement Settle(PlinkoNet.Result result, double now, float? balance, Func<int, bool> changeCash)
    {
        if (!Accept(result, now)) return Settlement.Ignored;
        bool applied = false;
        try
        {
            if (balance == null || !float.IsFinite(balance.Value)) return Settlement.Unavailable;
            if (balance.Value < TotalBet) return Settlement.InsufficientFunds;
            int net = result.TotalWin - TotalBet;
            applied = net == 0 || changeCash(net);
            return applied ? Settlement.Applied : Settlement.Unavailable;
        }
        finally
        {
            if (!applied) Abort();
        }
    }

    /// <summary>Waiting to Idle (refused, unanswered, session over). No money moved. False in any other phase.</summary>
    public bool Cancel()
    {
        if (State != Phase.Waiting) return false;
        State = Phase.Idle;
        return true;
    }

    /// <summary>Back to Idle from anywhere, with no ball and no win: the bet could not be taken.</summary>
    public void Abort()
    {
        State = Phase.Idle;
        Result = null;
    }

    /// <summary>True when a drop has waited WaitSeconds for its result (or the clock went backwards).</summary>
    public bool WaitExpired(double now) =>
        State == Phase.Waiting && (now < _since || now - _since >= WaitSeconds);

    /// <summary>0 at the top, 1 in the slot. 0 unless a ball is falling.</summary>
    public double Progress(double now)
    {
        if (State != Phase.Falling) return 0;
        if (now < _since) return 1; // the clock went backwards: do not hang
        double duration = Duration(Count);
        return now >= _since + duration ? 1 : (now - _since) / duration;
    }

    /// <summary>
    /// Falling to Idle once the fall is over, or at once with <paramref name="force"/> (the board was closed).
    /// True exactly once per accepted result: the amount is only for display.
    /// </summary>
    public bool TryLand(double now, bool force, out int win)
    {
        win = 0;
        if (State != Phase.Falling || Result == null) return false;
        if (!force && Progress(now) < 1) return false;
        State = Phase.Idle;
        win = Result.TotalWin;
        return true;
    }

    /// <summary>
    /// Where the ball is at progress t (0..1). x is in peg spacings from the board's middle, y in rows: -1 is the
    /// start above the top peg, row r is the peg of row r, PlinkoNet.Rows is the slot. The time is cut into
    /// Rows + 1 equal stretches: down to the top peg, then one hop per row. A bad path keeps the ball at the top.
    /// </summary>
    public static void BallAt(string path, double t, out double x, out double y)
    {
        x = 0;
        y = -1;
        if (PlinkoNet.SlotOf(path) < 0 || double.IsNaN(t)) return;
        t = Math.Max(0, Math.Min(1, t));

        double at = t * (PlinkoNet.Rows + 1);
        int stretch = Math.Min(PlinkoNet.Rows, (int)at);
        double f = at - stretch;
        if (stretch == 0)
        {
            y = -1 + f * f; // falls in, speeding up
            return;
        }

        int row = stretch - 1; // the peg this hop starts from
        double from = 0;
        for (int i = 0; i < row; i++) from += path[i] == PlinkoNet.Right ? 0.5 : -0.5;
        double to = from + (path[row] == PlinkoNet.Right ? 0.5 : -0.5);
        x = from + (to - from) * f;
        y = row + f - Bounce * Math.Sin(Math.PI * f);
    }
}
