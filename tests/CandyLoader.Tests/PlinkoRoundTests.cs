using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class PlinkoRoundTests
{
    private const string Path = "LRRLLRLRRRLL"; // 6 rights

    private static PlinkoNet.Result Result(PlinkoRound round, int bet, string path = Path)
    {
        int slot = PlinkoNet.SlotOf(path);
        return new PlinkoNet.Result(bet, path, slot, PlinkoNet.Win(bet, slot), round.RoundId);
    }

    [Fact]
    public void A_round_goes_idle_waiting_falling_idle_and_pays_once()
    {
        var round = new PlinkoRound();
        Assert.Equal(PlinkoRound.Phase.Idle, round.State);

        Assert.True(round.TryStart(100, 10));
        Assert.Equal(PlinkoRound.Phase.Waiting, round.State);
        Assert.Equal(100, round.Bet);

        Assert.True(round.Accept(Result(round, 100), 10.2));
        Assert.Equal(PlinkoRound.Phase.Falling, round.State);

        Assert.False(round.TryLand(10.2 + PlinkoRound.FallSeconds - 0.01, false, out _));
        Assert.True(round.TryLand(10.2 + PlinkoRound.FallSeconds, false, out int win));
        Assert.Equal(50, win);
        Assert.Equal(PlinkoRound.Phase.Idle, round.State);
        Assert.True(round.Landed);

        // Landing again, forced or not, pays nothing more.
        Assert.False(round.TryLand(99, false, out int again));
        Assert.Equal(0, again);
        Assert.False(round.TryLand(99, true, out again));
        Assert.Equal(0, again);
    }

    [Fact]
    public void Closing_the_board_lands_the_ball_at_once_and_the_timer_does_not_pay_again()
    {
        var round = new PlinkoRound();
        round.TryStart(10, 0);
        round.Accept(Result(round, 10, "RRRRRRRRRRRR"), 0);
        Assert.True(round.TryLand(0.1, true, out int win));
        Assert.Equal(200, win);
        Assert.False(round.TryLand(10, false, out _));
    }

    [Fact]
    public void Only_one_ball_at_a_time()
    {
        var round = new PlinkoRound();
        Assert.True(round.TryStart(10, 0));
        Assert.False(round.TryStart(10, 0));
        round.Accept(Result(round, 10), 0);
        Assert.False(round.TryStart(10, 1));
        round.TryLand(0, true, out _);
        Assert.True(round.TryStart(10, 5));
    }

    [Theory]
    [InlineData(0)] [InlineData(-5)]
    public void A_bet_below_one_does_not_start(int bet)
    {
        var round = new PlinkoRound();
        Assert.False(round.TryStart(bet, 0));
        Assert.Equal(PlinkoRound.Phase.Idle, round.State);
    }

    [Fact]
    public void A_result_nobody_asked_for_is_refused()
    {
        var round = new PlinkoRound();
        Assert.False(round.Accept(Result(round, 100), 0)); // idle
        Assert.Equal(PlinkoRound.Phase.Idle, round.State);

        round.TryStart(100, 0);
        Assert.False(round.Accept(Result(round, 500), 0)); // another bet than the one sent
        Assert.Equal(PlinkoRound.Phase.Waiting, round.State);

        Assert.True(round.Accept(Result(round, 100), 0));
        Assert.False(round.Accept(Result(round, 100), 0)); // a second result for the same drop
        Assert.True(round.TryLand(0, true, out int win));
        Assert.Equal(50, win);
    }

    [Fact]
    public void A_result_that_does_not_hang_together_is_refused()
    {
        var round = new PlinkoRound();
        round.TryStart(100, 0);
        Assert.False(round.Accept(new PlinkoNet.Result(100, Path, 6, 2000, round.RoundId), 0));
        Assert.False(round.Accept(new PlinkoNet.Result(100, Path, 12, 2000, round.RoundId), 0));
        Assert.False(round.Accept(new PlinkoNet.Result(100, "LRX", 0, 2000, round.RoundId), 0));
        Assert.Equal(PlinkoRound.Phase.Waiting, round.State);
    }

    [Fact]
    public void Matching_result_cannot_pay_once_wait_has_expired_even_before_tick()
    {
        var round = new PlinkoRound();
        Assert.True(round.TryStart(100, 11));
        var result = Result(round, 100);
        int changes = 0;
        Assert.Equal(PlinkoRound.Settlement.Ignored, round.Settle(result, 11 + PlinkoRound.WaitSeconds,
            100, _ => { changes++; return true; }));
        Assert.Equal(0, changes);
        Assert.True(round.Cancel());
    }

    [Fact]
    public void Cancel_ends_a_wait_but_never_a_falling_ball()
    {
        var round = new PlinkoRound();
        Assert.False(round.Cancel());
        round.TryStart(100, 0);
        Assert.True(round.Cancel());
        Assert.Equal(PlinkoRound.Phase.Idle, round.State);
        Assert.False(round.Accept(Result(round, 100), 1)); // the late answer of a cancelled drop

        round.TryStart(100, 2);
        round.Accept(Result(round, 100), 2);
        Assert.False(round.Cancel());
        Assert.Equal(PlinkoRound.Phase.Falling, round.State);
    }

    [Fact]
    public void A_reconnected_player_never_accepts_the_previous_sessions_result()
    {
        var previous = new PlinkoRound();
        Assert.True(previous.TryStart(100, 0));
        var oldResult = Result(previous, 100);
        var current = new PlinkoRound();
        Assert.True(current.TryStart(100, 0));
        Assert.False(current.Accept(oldResult, 0.1));
        Assert.True(current.Accept(Result(current, 100), 0.2));
    }

    [Fact]
    public void Abort_drops_a_falling_ball_without_a_win()
    {
        var round = new PlinkoRound();
        round.TryStart(100, 0);
        round.Accept(Result(round, 100), 0);
        round.Abort();
        Assert.Equal(PlinkoRound.Phase.Idle, round.State);
        Assert.False(round.Landed);
        Assert.False(round.TryLand(100, true, out int win));
        Assert.Equal(0, win);
    }

    [Fact]
    public void The_wait_expires_only_while_waiting()
    {
        var round = new PlinkoRound();
        Assert.False(round.WaitExpired(1000));
        round.TryStart(100, 10);
        Assert.False(round.WaitExpired(10 + PlinkoRound.WaitSeconds - 0.01));
        Assert.True(round.WaitExpired(10 + PlinkoRound.WaitSeconds));
        Assert.True(round.WaitExpired(5)); // a clock that went backwards must not leave the board stuck
        round.Accept(Result(round, 100), 11);
        Assert.False(round.WaitExpired(1000));
    }

    [Fact]
    public void Progress_runs_from_zero_to_one_and_a_backwards_clock_lands_the_ball()
    {
        var round = new PlinkoRound();
        Assert.Equal(0, round.Progress(5));
        round.TryStart(100, 10);
        round.Accept(Result(round, 100), 10);
        Assert.Equal(0, round.Progress(10));
        Assert.Equal(0.5, round.Progress(10 + PlinkoRound.FallSeconds / 2), 6);
        Assert.Equal(1, round.Progress(10 + PlinkoRound.FallSeconds * 3));
        Assert.True(round.TryLand(3, false, out _)); // now < start
    }

    [Fact]
    public void The_fall_is_at_least_as_long_as_the_hosts_cooldown()
    {
        Assert.True(PlinkoRound.FallSeconds >= PlinkoNet.CooldownSeconds);
    }

    [Fact]
    public void The_ball_starts_above_the_top_peg_and_ends_in_its_slot()
    {
        PlinkoRound.BallAt(Path, 0, out double x, out double y);
        Assert.Equal(0, x, 6);
        Assert.Equal(-1, y, 6);

        foreach (var path in new[] { Path, "LLLLLLLLLLLL", "RRRRRRRRRRRR", "RLRLRLRLRLRR" })
        {
            PlinkoRound.BallAt(path, 1, out x, out y);
            Assert.Equal(PlinkoNet.SlotOf(path) - PlinkoNet.Rows / 2.0, x, 6);
            Assert.Equal(PlinkoNet.Rows, y, 6);
        }
    }

    [Fact]
    public void The_ball_passes_each_peg_of_its_path()
    {
        // Thirteen equal stretches: one down to the top peg, then one per row.
        int stretches = PlinkoNet.Rows + 1;
        double offset = 0;
        for (int row = 0; row <= PlinkoNet.Rows; row++)
        {
            PlinkoRound.BallAt(Path, (row + 1) / (double)stretches, out double x, out double y);
            Assert.Equal(offset, x, 6);
            Assert.Equal(row, y, 6);
            if (row < PlinkoNet.Rows) offset += Path[row] == 'R' ? 0.5 : -0.5;
        }
    }

    [Fact]
    public void The_ball_never_leaves_the_board()
    {
        foreach (var path in new[] { Path, "LLLLLLLLLLLL", "RRRRRRRRRRRR" })
        {
            for (int i = -10; i <= 1010; i++)
            {
                PlinkoRound.BallAt(path, i / 1000.0, out double x, out double y);
                Assert.InRange(x, -PlinkoNet.Rows / 2.0, PlinkoNet.Rows / 2.0);
                Assert.InRange(y, -1.5, PlinkoNet.Rows);
            }
        }
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("LRX")] [InlineData("LRLRLRLRLRLRL")]
    public void A_bad_path_keeps_the_ball_at_the_top(string? path)
    {
        PlinkoRound.BallAt(path!, 0.7, out double x, out double y);
        Assert.Equal(0, x);
        Assert.Equal(-1, y);
    }

    [Theory]
    [InlineData(0, "0")] [InlineData(999, "999")] [InlineData(1000, "1.000")] [InlineData(1000000, "1.000.000")]
    [InlineData(-2500, "-2.500")]
    public void Amounts_use_dots_for_thousands(int amount, string expected) =>
        Assert.Equal(expected, PanelText.Amount(amount));
}
