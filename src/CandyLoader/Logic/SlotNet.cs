#nullable enable
using System;
using System.Linq;
using CandyLoader.Logic.Net;

namespace CandyLoader.Logic;

/// <summary>The synced value of the slot.bets state key.</summary>
public sealed class SlotBetsValue
{
    public int Lowest { get; set; }
    public int Highest { get; set; }
    public int[] List { get; set; } = Array.Empty<int>();
}

/// <summary>Pure rules for the slot module's network state. No game references.</summary>
public static class SlotNet
{
    public const string ModuleId = "slot";
    public const string DisplayName = "Slot";
    public const int Version = 1;
    public const string Key = "slot.bets";
    public const string FeatureEditBets = "slot.bets.edit";

    private const string InvalidList = "Geçersiz bahis listesi.";

    public static string Encode(int lowest, int highest) =>
        Json.Write(new SlotBetsValue { Lowest = lowest, Highest = highest, List = BetLadder.Build(lowest, highest) });

    /// <summary>For the game's own list; lowest and highest are its first and last items.</summary>
    public static string EncodeList(int[] list) =>
        Json.Write(new SlotBetsValue
        {
            Lowest = list.Length > 0 ? list[0] : 0,
            Highest = list.Length > 0 ? list[list.Length - 1] : 0,
            List = list
        });

    // Raw shape used for decoding, so explicit JSON nulls and missing members can be told apart from 0.
    private sealed class RawValue
    {
        public int? Lowest { get; set; }
        public int? Highest { get; set; }
        public int?[]? List { get; set; }
    }

    /// <summary>Structural check for untrusted text. Never throws.</summary>
    public static bool TryDecode(string value, out SlotBetsValue? v)
    {
        v = null;
        try
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            if (!Json.TryRead<RawValue>(value, out var raw) || raw == null) return false;
            if (raw.Lowest == null || raw.Highest == null || raw.List == null) return false;
            var items = raw.List;
            if (items.Length == 0 || items.Length > BetLadder.MaxSteps) return false;

            var list = new int[items.Length];
            for (var i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (item == null) return false;
                if (item.Value < BetLadder.MinAllowed || item.Value > BetLadder.MaxAllowed) return false;
                if (i > 0 && item.Value <= list[i - 1]) return false;
                list[i] = item.Value;
            }
            if (list[0] != raw.Lowest.Value || list[list.Length - 1] != raw.Highest.Value) return false;

            v = new SlotBetsValue { Lowest = raw.Lowest.Value, Highest = raw.Highest.Value, List = list };
            return true;
        }
        catch (Exception)
        {
            v = null;
            return false;
        }
    }

    /// <summary>Host check for requests: null when valid, otherwise a Turkish error.</summary>
    public static string? Validate(string value, int[]? gameDefaults)
    {
        if (!TryDecode(value, out var v) || v == null) return InvalidList;
        if (gameDefaults != null && v.List.SequenceEqual(gameDefaults)) return null;
        var error = BetLadder.Validate(v.Lowest, v.Highest);
        if (error != null) return error;
        return v.List.SequenceEqual(BetLadder.Build(v.Lowest, v.Highest)) ? null : InvalidList;
    }

    /// <summary>An exact amount keeps its value, otherwise the nearest one. A bad old index maps to 0.</summary>
    public static int RemapIndex(int[] oldList, int[] newList, int oldIndex)
    {
        if (newList.Length == 0) return 0;
        if (oldIndex < 0 || oldIndex >= oldList.Length) return 0;
        return BetLadder.NearestIndex(newList, oldList[oldIndex]);
    }

    public static int GuardIndex(int index, int length)
    {
        if (length <= 0) return 0;
        return Math.Max(0, Math.Min(index, length - 1));
    }

    /// <summary>
    /// A guest clamped a host index against its old list; once the new list is there, the raw index applies
    /// when it fits it. Null when it does not fit.
    /// </summary>
    public static int? ResolvePending(int rawIndex, int length) =>
        rawIndex >= 0 && rawIndex < length ? rawIndex : (int?)null;

    public static int ClampSpin(int amount, int[] list)
    {
        if (list.Length == 0) return amount;
        return Math.Max(list[0], Math.Min(amount, list[list.Length - 1]));
    }

    public static ModuleSpec Module(string defaultValue, Func<int[]?> gameDefaults) => new()
    {
        Id = ModuleId,
        DisplayName = DisplayName,
        Version = Version,
        Keys =
        {
            new StateKeySpec
            {
                Key = Key,
                DefaultValue = defaultValue,
                EditFeature = FeatureEditBets,
                Validate = v => Validate(v, gameDefaults()),
                Describe = v => TryDecode(v, out var bets) && bets != null
                    ? $"Slot bahisleri {PhoneText.Money(bets.Lowest)} – {PhoneText.Money(bets.Highest)}" : "Slot bahisleri değişti"
            }
        }
    };
}
