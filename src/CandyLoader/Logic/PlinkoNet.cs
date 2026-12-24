#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using CandyLoader.Logic.Net;

namespace CandyLoader.Logic;

/// <summary>
/// Pure rules of the Plinko module: the synced bet limits, the pay table, the wire shapes of a drop and its
/// result, and the host-side handler that decides where a ball lands. No game references.
/// </summary>
public static class PlinkoNet
{
    public const string ModuleId = "plinko";
    public const string DisplayName = "Plinko";
    // v4 binds the entire batch and its reply to the publicly displayed slot weights.
    public const int Version = 4;
    public const string OddsKey = "plinko.odds";
    public const string OddsChanged = "Olasılıklar değişti. Yeni oranları kontrol et, sonra yeniden dene.";
    public const string InvalidOdds = "13 ağırlık 0 ile 10.000 arasında olmalı ve en az biri sıfırdan büyük olmalı.";
    public static string? ValidateOdds(string value) => PlinkoOdds.TryDecode(value, out _) ? null : InvalidOdds;
    public const string Key = "plinko.limits";
    public const string ActionDrop = "drop";
    public const string EventResult = "result";

    /// <summary>Rows of pegs; a path has one left/right step per row.</summary>
    public const int Rows = 12;
    /// <summary>Seconds a member has to wait between two accepted drops.</summary>
    public const double CooldownSeconds = 2.5;

    public const char Left = 'L';
    public const char Right = 'R';

    public const string InvalidLimits = "Geçersiz bahis sınırı.";
    public const string InvalidBet = "Geçersiz bahis.";
    public const string TooSoon = "Önceki topun inmesini bekle.";

    /// <summary>Pay table in hundredths, one entry per slot (slot = number of right steps, 0..Rows).</summary>
    public static readonly IReadOnlyList<int> Multipliers =
        Array.AsReadOnly(new[] { 2000, 500, 200, 140, 110, 90, 50, 90, 110, 140, 200, 500, 2000 });

    /// <summary>The value of the plinko.limits state key.</summary>
    public sealed record Limits(int Min, int Max);

    /// <summary>Min applies to each ball and Max to the entire drop, not to each ball independently.</summary>
    public static readonly IReadOnlyList<int> Counts = Array.AsReadOnly(new[] { 1, 2, 3, 5, 10 });

    public static bool FitsLimits(int bet, int count, Limits limits) =>
        Counts.Contains(count) && bet >= limits.Min && (long)bet * count <= limits.Max;

    internal static bool ValidStake(int bet, int count) =>
        Counts.Contains(count) && bet >= BetLadder.MinAllowed && (long)bet * count <= MaxRound;

    /// <summary>One host decision. Positional fields describe ball zero. Only TotalBet and TotalWin settle.</summary>
    public sealed record Result(int Bet, string Path, int Slot, int Win, Guid RoundId)
    {
        // At most nine additional immutable nodes. No retained caller array or mutable wire objects.
        private sealed record Extra(string Path, int Slot, Extra? Next);
        private Extra? Tail { get; init; }
        public PlinkoOdds Odds { get; internal init; } = PlinkoOdds.Default;
        public int Count { get; private init; } = 1;
        public int TotalBet => checked(Bet * Count);
        public int TotalWin
        {
            get
            {
                int sum = Win;
                for (var p = Tail; p != null; p = p.Next)
                    sum = checked(sum + PlinkoNet.Win(Bet, p.Slot));
                return sum;
            }
        }

        private Extra ExtraAt(int index)
        {
            if (index < 1 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            var p = Tail!;
            for (int i = 1; i < index; ++i) p = p.Next!;
            return p;
        }
        public string PathAt(int index) => index == 0 ? Path : ExtraAt(index).Path;
        public int SlotAt(int index) => index == 0 ? Slot : ExtraAt(index).Slot;

        // The public single-ball constructor also serves old callers and may carry invalid data.
        internal bool Consistent => RoundId != Guid.Empty && ValidStake(Bet, Count) &&
            Slot >= 0 && SlotOf(Path) == Slot && PlinkoNet.Win(Bet, Slot) == Win;

        public static Result FromPaths(int bet, Guid roundId, params string[] paths)
        {
            if (roundId == Guid.Empty || paths == null || !ValidStake(bet, paths.Length))
                throw new ArgumentException("Invalid Plinko batch");
            Extra? tail = null;
            for (int i = paths.Length - 1; i > 0; --i)
            {
                int slot = SlotOf(paths[i]);
                if (slot < 0) throw new ArgumentException("Invalid Plinko path", nameof(paths));
                tail = new Extra(paths[i], slot, tail);
            }
            int first = SlotOf(paths[0]);
            if (first < 0) throw new ArgumentException("Invalid Plinko path", nameof(paths));
            return new Result(bet, paths[0], first, PlinkoNet.Win(bet, first), roundId)
                { Count = paths.Length, Tail = tail };
        }
    }

    /// <summary>Largest stake one round may have. The top slot pays 20 times this, which still fits an int.</summary>
    public const int MaxRound = 100_000_000;

    public static readonly Limits DefaultLimits = new(10, 1000);

    // ---- kiosk ----

    /// <summary>State key of the kiosk's place in the world; the admin sets it.</summary>
    public const string KioskKey = "plinko.kiosk";

    public const string FeaturePlay = "plinko.play";
    public const string FeatureEditLimits = "plinko.limits.edit";
    public const string FeatureEditOdds = "plinko.odds.edit";
    public const string FeatureEditKiosk = "plinko.kiosk.edit";

    /// <summary>The key's value when no kiosk is placed.</summary>
    public const string NoKiosk = "none";

    public const string InvalidKiosk = "Geçersiz kabin yeri.";

    /// <summary>Largest distance from the world's origin a kiosk may have, in centimetres.</summary>
    public const int KioskReach = 10_000_000;

    /// <summary>Where the kiosk stands: centimetres in world space, and whole degrees around the vertical axis.</summary>
    public sealed record Kiosk(int X, int Y, int Z, int Yaw);

    private sealed class KioskWire
    {
        [JsonPropertyName("x")] public int? X { get; set; }
        [JsonPropertyName("y")] public int? Y { get; set; }
        [JsonPropertyName("z")] public int? Z { get; set; }
        [JsonPropertyName("yaw")] public int? Yaw { get; set; }
    }

    public static string EncodeKiosk(Kiosk? kiosk) => kiosk == null
        ? NoKiosk
        : Json.Write(new KioskWire { X = kiosk.X, Y = kiosk.Y, Z = kiosk.Z, Yaw = kiosk.Yaw });

    /// <summary>True for a usable value; kiosk is null when the value says there is none. Never throws.</summary>
    public static bool TryDecodeKiosk(string? value, out Kiosk? kiosk)
    {
        kiosk = null;
        if (value == NoKiosk) return true;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!Json.TryRead<KioskWire>(value, out var raw) || raw == null) return false;
        if (raw.X == null || raw.Y == null || raw.Z == null || raw.Yaw == null) return false;
        if (Math.Abs((long)raw.X.Value) > KioskReach || Math.Abs((long)raw.Y.Value) > KioskReach
            || Math.Abs((long)raw.Z.Value) > KioskReach) return false;
        if (raw.Yaw.Value < 0 || raw.Yaw.Value > 359) return false;
        kiosk = new Kiosk(raw.X.Value, raw.Y.Value, raw.Z.Value, raw.Yaw.Value);
        return true;
    }

    public static string? ValidateKiosk(string value) => TryDecodeKiosk(value, out _) ? null : InvalidKiosk;

    // ---- limits ----

    private sealed class LimitsWire
    {
        [JsonPropertyName("min")] public int? Min { get; set; }
        [JsonPropertyName("max")] public int? Max { get; set; }
    }

    public static string EncodeLimits(Limits limits) => Json.Write(new LimitsWire { Min = limits.Min, Max = limits.Max });

    /// <summary>
    /// Structural check for untrusted text: both members present and whole numbers. The range is judged by
    /// <see cref="ValidateLimits"/>. Never throws.
    /// </summary>
    public static bool TryDecodeLimits(string value, out Limits? limits)
    {
        limits = null;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!Json.TryRead<LimitsWire>(value, out var raw) || raw == null) return false;
        if (raw.Min == null || raw.Max == null) return false;
        limits = new Limits(raw.Min.Value, raw.Max.Value);
        return true;
    }

    /// <summary>Host check for the state key: null when valid, otherwise a Turkish error. Never throws.</summary>
    public static string? ValidateLimits(string value)
    {
        if (!TryDecodeLimits(value, out var l) || l == null) return InvalidLimits;
        return BetLadder.Validate(l.Min, l.Max, MaxRound);
    }

    /// <summary>The limits a stored value stands for; the default when it is absent or unusable.</summary>
    public static Limits LimitsOrDefault(string? value) =>
        value != null && ValidateLimits(value) == null && TryDecodeLimits(value, out var l) && l != null ? l : DefaultLimits;

    public static int ClampBet(int bet, Limits limits) => Math.Max(limits.Min, Math.Min(bet, limits.Max));

    // ---- pay table ----

    /// <summary>The slot a path ends in (its number of right steps), or -1 when it is not a Rows-long L/R path.</summary>
    public static int SlotOf(string path)
    {
        if (path == null || path.Length != Rows) return -1;
        var slot = 0;
        foreach (var c in path)
        {
            if (c == Right) slot++;
            else if (c != Left) return -1;
        }
        return slot;
    }

    /// <summary>floor(bet × multiplier / 100). 0 for a bet below 1 or a slot off the table; never overflows.</summary>
    public static int Win(int bet, int slot)
    {
        if (bet < 1 || slot < 0 || slot >= Multipliers.Count) return 0;
        var win = (long)bet * Multipliers[slot] / 100;
        return win > int.MaxValue ? int.MaxValue : (int)win;
    }

    /// <summary>Default distribution, including per-ball integer rounding.</summary>
    public static double ReturnPercent(int bet) => PlinkoOdds.Default.ReturnPercent(bet);

    /// <summary>"×20", "×1,4", "×0,5"; empty for a slot off the table.</summary>
    public static string MultiplierText(int slot)
    {
        if (slot < 0 || slot >= Multipliers.Count) return "";
        var m = Multipliers[slot];
        var whole = (m / 100).ToString(CultureInfo.InvariantCulture);
        var rest = m % 100;
        if (rest == 0) return "×" + whole;
        var digits = rest % 10 == 0 ? (rest / 10).ToString(CultureInfo.InvariantCulture)
            : rest.ToString("00", CultureInfo.InvariantCulture);
        return "×" + whole + "," + digits;
    }

    // ---- drop and result ----

    private sealed class DropWire
    {
        [JsonPropertyName("roundId")] public Guid RoundId { get; set; }
        [JsonPropertyName("count")] public int Count { get; set; }
        [JsonPropertyName("odds")] public string? Odds { get; set; }
        [JsonPropertyName("bet")] public int? Bet { get; set; }
    }

    private sealed class ResultWire
    {
        [JsonPropertyName("roundId")] public Guid RoundId { get; set; }
        [JsonPropertyName("count")] public int Count { get; set; }
        [JsonPropertyName("odds")] public string? Odds { get; set; }
        [JsonPropertyName("bet")] public int? Bet { get; set; }
        [JsonPropertyName("balls")] public BallWire[]? Balls { get; set; }
    }

    private sealed class BallWire
    {
        [JsonPropertyName("path")] public string? Path { get; set; }
        [JsonPropertyName("slot")] public int? Slot { get; set; }
        [JsonPropertyName("win")] public int? Win { get; set; }
    }

    public static string EncodeDrop(int bet, Guid roundId) => EncodeDrop(bet, roundId, 1);

    public static string EncodeDrop(int bet, Guid roundId, int count) =>
        EncodeDrop(bet, roundId, count, PlinkoOdds.Default);

    public static string EncodeDrop(int bet, Guid roundId, int count, PlinkoOdds odds) =>
        Json.Write(new DropWire { RoundId = roundId, Count = count, Odds = odds.Encode(), Bet = bet });

    /// <summary>Structural check for untrusted action data. Never throws.</summary>
    public static bool TryDecodeDrop(string data, out int bet, out Guid roundId)
    {
        // Callers without a count must never silently reinterpret a group as one ball.
        if (TryDecodeDrop(data, out bet, out roundId, out int count) && count == 1) return true;
        bet = 0;
        roundId = Guid.Empty;
        return false;
    }

    public static bool TryDecodeDrop(string data, out int bet, out Guid roundId, out int count) =>
        TryDecodeDrop(data, out bet, out roundId, out count, out _);

    public static bool TryDecodeDrop(string data, out int bet, out Guid roundId, out int count, out PlinkoOdds? odds)
    {
        odds = null;
        count = 0;
        bet = 0;
        roundId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(data) || data.Length > 256) return false;
        if (!Json.TryRead<DropWire>(data, out var raw) || raw?.Bet == null ||
            raw.RoundId == Guid.Empty || !Counts.Contains(raw.Count) ||
            !PlinkoOdds.TryDecode(raw.Odds, out odds)) return false;
        count = raw.Count;
        roundId = raw.RoundId;
        bet = raw.Bet.Value;
        return true;
    }

    public static string EncodeResult(Result result)
    {
        var balls = new BallWire[result.Count];
        for (int i = 0; i < balls.Length; ++i)
        {
            int slot = result.SlotAt(i);
            balls[i] = new BallWire { Path = result.PathAt(i), Slot = slot,
                Win = i == 0 ? result.Win : Win(result.Bet, slot) };
        }
        return Json.Write(new ResultWire { RoundId = result.RoundId, Count = result.Count, Odds = result.Odds.Encode(), Bet = result.Bet, Balls = balls });
    }

    /// <summary>
    /// Reads a result and checks that it hangs together: a bet inside the allowed range, a Rows-long L/R path,
    /// the slot that path ends in and the win the table gives for it. Never throws.
    /// </summary>
    public static bool TryDecodeResult(string data, out Result? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(data) || data.Length > 2048) return false;
        if (!Json.TryRead<ResultWire>(data, out var raw) || raw == null || raw.RoundId == Guid.Empty) return false;
        if (raw.Bet == null || !ValidStake(raw.Bet.Value, raw.Count) || raw.Balls?.Length != raw.Count)
            return false;
        if (!PlinkoOdds.TryDecode(raw.Odds, out var odds) || odds == null) return false;
        var paths = new string[raw.Count];
        for (int i = 0; i < paths.Length; ++i)
        {
            var ball = raw.Balls[i];
            if (ball?.Path == null) return false;
            int slot = SlotOf(ball.Path);
            if (slot < 0 || odds[slot] == 0 || ball.Slot != slot || ball.Win != Win(raw.Bet.Value, slot)) return false;
            paths[i] = ball.Path;
        }
        result = Result.FromPaths(raw.Bet.Value, raw.RoundId, paths) with { Odds = odds };
        return true;
    }

    public static string OutOfLimits(Limits limits) =>
        string.Format(CultureInfo.InvariantCulture, "Bahis {0} ile {1} arasında olmalı.", limits.Min, limits.Max);

    public static string OutOfLimits(Limits limits, int count) => count == 1 ? OutOfLimits(limits)
        : string.Format(CultureInfo.InvariantCulture, "Top başına en az {0}, toplam en fazla {1}.", limits.Min, limits.Max);

    // ---- module ----

    /// <summary>
    /// The module as the host runs it. <paramref name="nextInt"/> returns a number from 0 up to, but not
    /// including, its argument; <paramref name="nowSeconds"/> is any clock in seconds. The cooldown book lives
    /// in the returned spec, keyed by member key, and never leaves it. <paramref name="nameOf"/> gives the display
    /// name behind a member key; with it, a 20× win is told to everybody.
    /// </summary>
    public static ModuleSpec Spec(Func<int, int> nextInt, Func<double> nowSeconds, Func<string, string>? nameOf = null)
    {
        var lastDrop = new Dictionary<string, double>(StringComparer.Ordinal);
        double? lastCheer = null;

        ActionOutcome Drop(ActionContext ctx)
        {
            if (!TryDecodeDrop(ctx.Data, out var bet, out var roundId, out var count, out var odds) || odds == null)
                return Refuse(InvalidBet);

            // The request quotes the visible settings. Only the server's profile is authoritative.
            var active = ctx.State?.Get(OddsKey)?.Value ?? PlinkoOdds.Default.Encode();
            if (odds.Encode() != active) return Refuse(OddsChanged);

            var limits = LimitsOrDefault(ctx.State?.Get(Key)?.Value);
            if (!FitsLimits(bet, count, limits)) return Refuse(OutOfLimits(limits, count));

            var member = ctx.MemberKey ?? "";
            var now = nowSeconds();
            // A clock that went backwards (now < last) must not lock the member out.
            if (lastDrop.TryGetValue(member, out var last) && now >= last && now - last < CooldownSeconds)
                return Refuse(TooSoon);

            var paths = new string[count];
            for (int n = 0; n < count; ++n)
                paths[n] = odds.Draw(nextInt);

            var result = Result.FromPaths(bet, roundId, paths) with { Odds = odds };
            Forget(lastDrop, now);
            lastDrop[member] = now;
            var outcome = new ActionOutcome
            {
                ToSender = { new EventBody { Module = ModuleId, Name = EventResult, Data = EncodeResult(result) } }
            };
            if (nameOf != null && PlinkoCheer.Deserves(result)
                && !(lastCheer is { } told && now >= told && now - told < PlinkoCheer.PauseSeconds))
            {
                lastCheer = now;
                outcome.Broadcast.Add(new EventBody
                {
                    Module = ModuleId,
                    Name = PlinkoCheer.Event,
                    Data = new PlinkoCheer(roundId, nameOf(member), result.TotalWin, count).Encode()
                });
            }
            return outcome;
        }

        return new ModuleSpec
        {
            Id = ModuleId,
            DisplayName = DisplayName,
            Version = Version,
            Keys =
            {
                new StateKeySpec
                {
                    Key = Key,
                    DefaultValue = EncodeLimits(DefaultLimits),
                    EditFeature = FeatureEditLimits,
                    Validate = ValidateLimits,
                    Describe = v => LimitsOrDefault(v) is var l ? $"Plinko bahisleri {PhoneText.Money(l.Min)} – {PhoneText.Money(l.Max)}" : ""
                },
                new StateKeySpec
                {
                    Key = OddsKey,
                    DefaultValue = PlinkoOdds.Default.Encode(),
                    EditFeature = FeatureEditOdds,
                    Validate = ValidateOdds,
                    Describe = _ => "Plinko oranları değişti"
                },
                new StateKeySpec
                {
                    Key = KioskKey,
                    DefaultValue = NoKiosk,
                    EditFeature = FeatureEditKiosk,
                    Validate = ValidateKiosk,
                    Describe = v => v == NoKiosk ? "Plinko kabini kaldırıldı" : "Plinko kabini yerleştirildi"
                }
            },
            Actions = { new ActionSpec { Name = ActionDrop, Feature = FeaturePlay, Handle = Drop } }
        };
    }

    private static ActionOutcome Refuse(string error) => new() { Error = error };

    /// <summary>Drops entries whose cooldown is over (or that lie in the clock's future) once the book has grown.</summary>
    private static void Forget(Dictionary<string, double> lastDrop, double now)
    {
        if (lastDrop.Count < 64) return;
        foreach (var key in lastDrop.Where(p => !(now >= p.Value && now - p.Value < CooldownSeconds)).Select(p => p.Key).ToList())
            lastDrop.Remove(key);
    }
}
