using System.Diagnostics;
using System.Security.Cryptography;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Net;
using Il2CppFishNet;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Money;
using MelonLoader;

namespace CandyLoader.Modules;

/// <summary>
/// The Plinko module in the game: the synced plinko.limits, this player's own ball (PlinkoRound) and its cash.
/// The host determines the result. Each player settles the net amount once, before animation.
/// The board can close even after the money manager disappears. Main thread only. Every
/// game call is guarded; nothing here throws into the game loop.
/// </summary>
internal static class PlinkoModule
{
    private enum Table { Host, Guest, Local, Closed }

    private const string NotAllowed = "You do not have permission.";
    private const string NotNow = "You cannot change this now.";
    private const string SendFailed = "Request could not be sent.";
    private const string NoSave = "Load a save to play.";
    private const string NoSaveLimits = "Load a save to configure.";
    private const string Busy = "Wait for the current round to finish.";
    private const string NoCash = "Insufficient cash.";
    private const string Refused = "Stake was declined.";
    private const string NoAnswer = "No reply from the host. No stake taken.";
    private const string SessionOver = "Session ended. No stake taken.";
    private const string CashFailed = "Cash could not be updated. No stake taken.";
    private const string Broken = "Plinko failed. See the log.";
    private const string GuestNoMod = "CandyLoader is missing from this host. Plinko is unavailable.";
    private const string GuestRejected = "The host rejected the connection. Plinko is unavailable.";
    private const string GuestConnecting = "Connecting to host. Try again shortly.";
    private const string GuestNetOff = "CandyNet is disabled. Plinko is unavailable in another player's world.";

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly PlinkoRound Ball = new();
    private static readonly HashSet<string> LoggedErrors = new();
    private static bool _initialized;

    // The limits in force, from StateApplied (the host's world, or the host's value on a guest). Null without one.
    private static PlinkoNet.Limits? _limits;
    private static PlinkoOdds _quote = PlinkoOdds.Default;
    public static PlinkoOdds Odds { get; private set; } = PlinkoOdds.Default;
    public static PlinkoOdds DisplayOdds => Ball.State == PlinkoRound.Phase.Idle ? Odds : _quote;

    // Single player without a CandyNet session: the same rules, run here. Built once, so its cooldown book lasts.
    private static ActionSpec? _localDrop;

    // Guest messages
    private static bool _sending;
    private static string? _sendError;
    private static long _dropId;
    private static long _limitsId;

    private static double Now => Clock.Elapsed.TotalSeconds;

    /// <summary>The board's status line: the last win, a refusal, or what the ball is doing.</summary>
    public static StatusLine Status { get; private set; } = StatusLine.Ok("");

    /// <summary>The Plinko tab's status line: what the last limits change did.</summary>
    public static StatusLine LimitsStatus { get; private set; } = StatusLine.Ok("");

    /// <summary>
    /// The module as this copy carries it. The host session keeps the spec it was started with, and with it the
    /// cooldown book. Steps come from the system's cryptographic generator.
    /// </summary>
    public static ModuleSpec Spec(bool forHost = false)
    {
        var spec = PlinkoNet.Spec(RandomNumberGenerator.GetInt32, () => Clock.Elapsed.TotalSeconds, NetRuntime.MemberName);
        var drop = spec.Actions.First(a => a.Name == PlinkoNet.ActionDrop);
        var decide = drop.Handle;
        drop.Handle = ctx =>
        {
            var outcome = decide(ctx);
            Book(ctx.MemberKey, outcome);
            return outcome;
        };
        return spec;
    }

    /// <summary>The house's rounds of this session, for the owner's phone. Written where rounds are decided.</summary>
    public static HouseLedger Ledger { get; } = new();

    /// <summary>Notes a decided round. Reading along only: a failure here never touches the round.</summary>
    private static void Book(string memberKey, ActionOutcome outcome)
    {
        try
        {
            if (outcome.Error != null) return;
            foreach (var e in outcome.ToSender)
                if (e.Name == PlinkoNet.EventResult && PlinkoNet.TryDecodeResult(e.Data, out var r) && r != null)
                    Ledger.Add(NetRuntime.MemberName(memberKey), r.TotalBet, r.TotalWin);
        }
        catch (Exception e)
        {
            ErrorOnce("ledger", e);
        }
    }

    /// <summary>Subscribes to NetRuntime. Called once, before NetRuntime.Init.</summary>
    public static void Init()
    {
        if (_initialized) return;
        _initialized = true;
        NetRuntime.StateApplied += OnStateApplied;
        NetRuntime.Vanilla += OnVanilla;
        NetRuntime.RequestDone += OnRequestDone;
        NetRuntime.EventArrived += OnEvent;
    }

    // ---- limits ----

    /// <summary>The synced limits, or the default without a session.</summary>
    public static PlinkoNet.Limits Limits => _limits ?? PlinkoNet.DefaultLimits;

    /// <summary>True when a session carries the setting and this player may change it.</summary>
    public static bool CanEditLimits => !NoSession && NetRuntime.Can(PlinkoNet.FeatureEditLimits);
    public static bool CanEditOdds => !NoSession && NetRuntime.Can(PlinkoNet.FeatureEditOdds);
    public static bool CanEditKiosk => !NoSession && NetRuntime.Can(PlinkoNet.FeatureEditKiosk);

    /// <summary>True when this copy is a guest in somebody else's game.</summary>
    public static bool IsGuest => NetRuntime.Host == null && NetRuntime.Client != null;

    /// <summary>True when no session carries the limits (main menu, or CandyNet off): nothing to change then.</summary>
    public static bool NoSession => NetRuntime.Host == null && NetRuntime.Client == null;

    public static void ClearLimitsStatus() => LimitsStatus = StatusLine.Ok("");

    public static void SetOdds(PlinkoOdds odds)
    {
        if (odds == null || Ball.State != PlinkoRound.Phase.Idle)
        {
            LimitsStatus = StatusLine.Error(odds == null ? PlinkoNet.InvalidOdds : Busy);
            return;
        }
        SetKey(PlinkoNet.OddsKey, PlinkoNet.FeatureEditOdds, odds.Encode());
    }

    /// <summary>Changes plinko.limits; the outcome is in LimitsStatus. A guest's answer arrives later. Never throws.</summary>
    public static void SetLimits(int min, int max)
    {
        string? invalid = BetLadder.Validate(min, max, PlinkoNet.MaxRound);
        if (invalid != null)
        {
            _limitsId = 0;
            LimitsStatus = StatusLine.Error(invalid);
            return;
        }
        SetKey(PlinkoNet.Key, PlinkoNet.FeatureEditLimits, PlinkoNet.EncodeLimits(new PlinkoNet.Limits(min, max)));
    }

    /// <summary>Changes plinko.kiosk (null removes the kiosk); the outcome is in LimitsStatus. Never throws.</summary>
    public static void SetKiosk(PlinkoNet.Kiosk? kiosk) => SetKey(PlinkoNet.KioskKey, PlinkoNet.FeatureEditKiosk, PlinkoNet.EncodeKiosk(kiosk));

    /// <summary>The place button found no spot (no player in the world yet): say so instead of staying silent.</summary>
    public static void NoKioskSpot()
    {
        _limitsId = 0;
        LimitsStatus = StatusLine.Error("No cabinet location found. Try while standing in the world.");
    }

    private static void SetKey(string key, string feature, string value)
    {
        try
        {
            _limitsId = 0;
            if (NetRuntime.Host != null)
            {
                var outcome = NetRuntime.HostSet(key, value, out string? error);
                LimitsStatus = outcome switch
                {
                    HostSetOutcome.Applied => StatusLine.Ok("Saved."),
                    HostSetOutcome.SessionOnly => PanelText.InMemory,
                    HostSetOutcome.Unchanged => StatusLine.Ok("No change needed."),
                    HostSetOutcome.Refused => StatusLine.Error(NetRuntime.Clean(error ?? "Setting could not be applied.")),
                    _ => StatusLine.Error(NoSaveLimits),
                };
                return;
            }

            var client = NetRuntime.Client;
            if (client == null) { LimitsStatus = StatusLine.Error(NoSaveLimits); return; }
            if (client.Phase != ClientPhase.Joined) { LimitsStatus = StatusLine.Error(NotNow); return; }
            if (!client.Can(feature)) { LimitsStatus = StatusLine.Error(NotAllowed); return; }

            if (Send(() => (NetRuntime.ClientRequest(key, value, out long id), id), out long reqId, out string? sendError))
            {
                _limitsId = reqId;
                LimitsStatus = StatusLine.Ok("Request sent.");
            }
            else
            {
                LimitsStatus = StatusLine.Error("Declined: " + NetRuntime.Clean(sendError ?? SendFailed));
            }
        }
        catch (Exception e)
        {
            ErrorOnce("SetKey", e);
            LimitsStatus = StatusLine.Error(Broken);
        }
    }

    private static void OnStateApplied(StateEntry entry)
    {
        try
        {
            if (entry.Key == PlinkoNet.OddsKey)
            {
                if (PlinkoOdds.TryDecode(entry.Value, out var odds) && odds != null)
                    Odds = odds;
                else
                    ErrorOnce("bad odds", new FormatException(PlinkoNet.InvalidOdds));
                return;
            }
            if (entry.Key == PlinkoNet.KioskKey)
            {
                PlinkoNet.TryDecodeKiosk(entry.Value, out var kiosk);
                PlinkoKiosk.Set(kiosk);
                return;
            }
            if (entry.Key != PlinkoNet.Key) return;
            if (PlinkoNet.ValidateLimits(entry.Value) != null)
                ErrorOnce("bad value", new FormatException("Could not read plinko.limits; using defaults."));
            _limits = PlinkoNet.LimitsOrDefault(entry.Value);
        }
        catch (Exception e)
        {
            ErrorOnce("StateApplied", e);
        }
    }

    /// <summary>
    /// The session ended. A drop still waiting for its result will never get one: no bet was taken, so it just
    /// ends. A falling ball is already settled. Only its animation remains.
    /// </summary>
    private static void OnVanilla()
    {
        try
        {
            _limits = null;
            Odds = _quote = PlinkoOdds.Default;
            PlinkoKiosk.Set(null);
            Ledger.Reset();
            _cheer = null;
            _dropId = 0;
            _limitsId = 0;
            LimitsStatus = StatusLine.Ok("");
            if (Ball.Cancel()) Status = StatusLine.Error(SessionOver);
            else Land(Now, force: true);
        }
        catch (Exception e)
        {
            ErrorOnce("Vanilla", e);
        }
    }

    // ---- the ball ----

    public static PlinkoRound.Phase Phase => Ball.State;
    public static int Count => Ball.Count;

    /// <summary>The ball that is falling or the last one that landed; null when there is none to draw.</summary>
    public static PlinkoNet.Result? Result => Ball.Result;

    /// <summary>True while the last ball lies in its slot.</summary>
    public static bool Landed => Ball.Landed;

    /// <summary>Normalized group time. Use PlinkoRound.BallProgress for individual marbles.</summary>
    public static double Progress => Ball.Progress(Now);

    /// <summary>This player's cash, or null while it cannot be read (no save loaded).</summary>
    public static float? Cash
    {
        get
        {
            try
            {
                return TryMoney(out var money) ? money.cashBalance : null;
            }
            catch (Exception e)
            {
                ErrorOnce("cash", e);
                return null;
            }
        }
    }

    /// <summary>
    /// Asks for a ball. Nothing is sent when a ball is already out, the bet is outside the limits or the cash
    /// does not cover it; the reason is in Status. The bet is taken only when the result arrives. Never throws.
    /// </summary>
    public static void Drop(int bet) => Drop(bet, 1);

    public static void Drop(int bet, int count)
    {
        try
        {
            if (Ball.State != PlinkoRound.Phase.Idle) { Status = StatusLine.Error(Busy); return; }

            var table = CurrentTable(out string? closedWhy);
            if (table == Table.Closed) { Status = StatusLine.Error(closedWhy ?? Broken); return; }

            if (!NetRuntime.Can(PlinkoNet.FeaturePlay)) { Status = StatusLine.Error(NotAllowed); return; }

            float? cash = Cash;
            if (cash == null || !float.IsFinite(cash.Value)) { Status = StatusLine.Error(NoSave); return; }

            var limits = Limits;
            if (!PlinkoNet.Counts.Contains(count)) { Status = StatusLine.Error(PlinkoNet.InvalidBet); return; }
            if (!PlinkoNet.FitsLimits(bet, count, limits)) { Status = StatusLine.Error(PlinkoNet.OutOfLimits(limits, count)); return; }
            if (cash.Value < bet * count) { Status = StatusLine.Error(NoCash); return; }

            if (!Ball.TryStart(bet, Now, count)) { Status = StatusLine.Error(Busy); return; }
            Status = StatusLine.Ok("");
            _quote = table == Table.Local ? PlinkoOdds.Default : Odds;
            string data = PlinkoNet.EncodeDrop(bet, Ball.RoundId, count, _quote);

            switch (table)
            {
                case Table.Host:
                    // The result comes back through EventArrived inside this call. A refusal is only a log line
                    // there, so it is taken from the call and shown here.
                    bool ran = NetRuntime.HostAction(PlinkoNet.ModuleId, PlinkoNet.ActionDrop, data, out string? hostError);
                    if (Ball.Cancel()) Status = StatusLine.Error(NetRuntime.Clean(ran ? Refused : hostError ?? Refused));
                    break;

                case Table.Local:
                    DropLocally(data);
                    break;

                default:
                    _dropId = 0;
                    if (Send(() => (NetRuntime.ClientAction(PlinkoNet.ModuleId, PlinkoNet.ActionDrop, data, out long id), id),
                            out long actId, out string? sendError))
                    {
                        // The answer normally comes in a later frame. Should it have come inside the call, the
                        // ball is already falling and there is nothing left to follow.
                        if (Ball.State == PlinkoRound.Phase.Waiting) _dropId = actId;
                    }
                    else if (Ball.Cancel())
                    {
                        Status = StatusLine.Error(NetRuntime.Clean(sendError ?? SendFailed));
                    }
                    break;
            }
        }
        catch (Exception e)
        {
            ErrorOnce("Drop", e);
            if (Ball.Cancel()) Status = StatusLine.Error(Broken);
        }
    }

    /// <summary>Which table this player sits at. Closed comes with the Turkish reason.</summary>
    private static Table CurrentTable(out string? closedWhy)
    {
        closedWhy = null;
        if (NetRuntime.Host != null) return Table.Host;

        var client = NetRuntime.Client;
        if (client != null)
        {
            switch (client.Phase)
            {
                case ClientPhase.Joined: return Table.Guest;
                case ClientPhase.VanillaHost: closedWhy = GuestNoMod; break;
                case ClientPhase.Rejected: closedWhy = GuestRejected; break;
                default: closedWhy = GuestConnecting; break;
            }
            return Table.Closed;
        }

        // No session at all. In somebody else's game that means CandyNet is off here: only the host may decide a
        // ball. In this player's own game (single player, or a host whose session has not started) the same
        // rules run locally.
        if (IsClientOnly())
        {
            closedWhy = GuestNetOff;
            return Table.Closed;
        }
        return Table.Local;
    }

    private static bool IsClientOnly()
    {
        try
        {
            return InstanceFinder.NetworkManager != null && InstanceFinder.IsClientOnly;
        }
        catch (Exception e)
        {
            ErrorOnce("IsClientOnly", e);
            return false;
        }
    }

    private static void DropLocally(string data)
    {
        _localDrop ??= Spec().Actions.First(a => a.Name == PlinkoNet.ActionDrop);
        // No world state without a session: the handler then plays with the default limits, as Limits does.
        var state = new WorldState();
        var outcome = _localDrop.Handle(new ActionContext("", ScheduleAccess.AdminRole, data, state));
        if (outcome != null && outcome.Error == null)
            foreach (var e in outcome.Broadcast.Concat(outcome.ToSender))
                OnEvent(e);
        if (Ball.Cancel())
            Status = StatusLine.Error(NetRuntime.Clean(outcome?.Error ?? Refused));
    }

    /// <summary>
    /// A result from the host (or from the local table). Only the answer to this player's own waiting drop is
    /// taken; anything else is ignored. The net amount is settled here, once. With the board closed the ball lands at once.
    /// </summary>
    private static void OnEvent(EventBody e)
    {
        try
        {
            if (e == null || e.Module != PlinkoNet.ModuleId) return;
            if (e.Name == PlinkoCheer.Event)
            {
                // A newer one takes the place of one still waiting for its balls.
                if (PlinkoCheer.Decode(e.Data) is { } cheer) _cheer = (cheer, Now + cheer.Delay);
                return;
            }
            if (e.Name != PlinkoNet.EventResult) return;
            if (!PlinkoNet.TryDecodeResult(e.Data, out var result) || result == null) return;
            // If the shared configuration changed after the host made this decision,
            // keep the accepted snapshot rather than substituting the new one.
            if (!_quote.Equals(result.Odds)) return;
            double now = Now;
            var settlement = Ball.Settle(result, now, Cash, ChangeCash);
            if (settlement == PlinkoRound.Settlement.Ignored) return;
            _dropId = 0;
            if (settlement != PlinkoRound.Settlement.Applied)
            {
                Status = StatusLine.Error(settlement == PlinkoRound.Settlement.InsufficientFunds ? NoCash : CashFailed);
                return;
            }

            Status = StatusLine.Ok("");
            if (!PlinkoBoard.IsOpen) Land(now, force: true);
        }
        catch (Exception ex)
        {
            ErrorOnce("result", ex);
        }
    }

    /// <summary>Called every frame: lands a ball whose fall is over and gives up on a drop nobody answered.</summary>
    public static void Tick()
    {
        PlinkoKiosk.Tick();
        TellCheer();
        try
        {
            if (Ball.State == PlinkoRound.Phase.Idle) return;
            double now = Now;
            if (Ball.WaitExpired(now))
            {
                if (Ball.Cancel())
                {
                    _dropId = 0;
                    Status = StatusLine.Error(NoAnswer);
                }
                return;
            }
            Land(now, force: false);
        }
        catch (Exception e)
        {
            ErrorOnce("Tick", e);
        }
    }

    private static (PlinkoCheer Cheer, double At)? _cheer;

    /// <summary>Shows the last 20× win once its balls are down, and never over an announcement somebody wrote.</summary>
    private static void TellCheer()
    {
        if (_cheer is not { } next || Now < next.At || Attention.Busy) return;
        _cheer = null;
        // The winner's own open board already plays the jackpot.
        bool heard = PlinkoBoard.IsOpen && next.Cheer.RoundId == Ball.RoundId;
        Attention.Jackpot(next.Cheer.Text, silent: heard);
    }

    /// <summary>The board was closed (or a scene change dropped it): finish any active animation.</summary>
    public static void BoardClosed()
    {
        try
        {
            Land(Now, force: true);
        }
        catch (Exception e)
        {
            ErrorOnce("BoardClosed", e);
        }
    }

    /// <summary>Display the result. The transaction already happened on acceptance.</summary>
    private static void Land(double now, bool force)
    {
        if (!Ball.TryLand(now, force, out int win)) return;
        var result = Ball.Result;
        string box = result == null ? "" : result.Count == 1 ? PlinkoEnglish.Multiplier(result.Slot)
            : result.Count + " balls";
        if (win <= 0)
        {
            Status = StatusLine.Ok(box + " · No payout.");
            return;
        }
        Status = StatusLine.Ok(box + " · Payout " + PlinkoEnglish.Amount(win)
            + " · Net " + PlinkoEnglish.Amount(win - Ball.TotalBet));
    }

    // ---- guest answers ----

    /// <summary>
    /// Runs a NetRuntime.Client* call. When it does not send (not joined), RequestDone is raised inside the call;
    /// its error is caught here instead of being taken for the answer to an earlier message.
    /// </summary>
    private static bool Send(Func<(bool Sent, long Id)> call, out long id, out string? error)
    {
        _sending = true;
        _sendError = null;
        try
        {
            var (sent, sentId) = call();
            id = sentId;
            error = sent ? null : _sendError;
            return sent;
        }
        finally
        {
            _sending = false;
        }
    }

    private static void OnRequestDone(RequestFinished done)
    {
        try
        {
            if (_sending)
            {
                _sendError = done.Error;
                return;
            }
            if (_dropId != 0 && done.ReqId == _dropId)
            {
                _dropId = 0;
                // Ok: the result event follows on its own. Refused or unanswered: no bet was taken.
                if (!done.Ok && Ball.Cancel())
                    Status = StatusLine.Error(NetRuntime.Clean(done.Error ?? Refused));
                return;
            }
            if (_limitsId != 0 && done.ReqId == _limitsId)
            {
                _limitsId = 0;
                LimitsStatus = done.Ok
                    ? StatusLine.Ok("Applied.")
                    : StatusLine.Error("Declined: " + NetRuntime.Clean(done.Error));
            }
        }
        catch (Exception e)
        {
            ErrorOnce("RequestDone", e);
        }
    }

    // ---- cash ----

    private static bool TryMoney(out MoneyManager money)
    {
        money = null!;
        if (!NetworkSingleton<MoneyManager>.InstanceExists) return false;
        var instance = NetworkSingleton<MoneyManager>.Instance;
        if (instance == null) return false;
        money = instance;
        return true;
    }

    /// <summary>
    /// Adds to (or takes from) this player's cash. True when the balance moved. Should the game's call throw part
    /// way (its on-screen change line, say), the balance itself tells whether the money moved.
    /// </summary>
    private static bool ChangeCash(int amount)
    {
        float before;
        MoneyManager money;
        try
        {
            if (!TryMoney(out money)) return false;
            before = money.cashBalance;
        }
        catch (Exception e)
        {
            ErrorOnce("cash", e);
            return false;
        }

        try
        {
            money.ChangeCashBalance(amount, true, false);
            return true;
        }
        catch (Exception e)
        {
            ErrorOnce("ChangeCashBalance", e);
            try
            {
                return Math.Abs(money.cashBalance - before) >= 0.5f;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    internal static void ErrorOnce(string kind, Exception e)
    {
        if (LoggedErrors.Add(kind))
            Melon<CandyLoaderMod>.Logger.Error($"Plinko module error ({kind}): {e}");
    }
}
