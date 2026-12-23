#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CandyLoader.Logic;

/// <summary>Builds and validates the list of selectable slot machine bets. No game references.</summary>
public static class BetLadder
{
    public const int MinAllowed = 1;
    public const int MaxAllowed = 1_000_000;
    public const int MaxSteps = 20;

    private static readonly int[] Multipliers = { 1, 2, 5 };

    /// <summary>Returns null when the limits are valid, otherwise a Turkish error message.</summary>
    public static string? Validate(int lowest, int highest, int most = MaxAllowed)
    {
        if (lowest < MinAllowed) return "En düşük bahis en az 1 olmalı.";
        if (highest > most)
            return "En yüksek bahis en çok " + most.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.') + " olabilir.";
        if (lowest > highest) return "En düşük bahis en yüksek bahisten büyük olamaz.";
        return null;
    }

    public static int[] Build(int lowest, int highest)
    {
        var error = Validate(lowest, highest);
        if (error != null) throw new ArgumentException(error);

        var values = new List<int> { lowest, highest };
        for (long scale = 1; scale <= MaxAllowed; scale *= 10)
        {
            foreach (var m in Multipliers)
            {
                long v = m * scale;
                if (v > lowest && v < highest) values.Add((int)v);
            }
        }
        return values.Distinct().OrderBy(v => v).ToArray();
    }

    public static bool TryParse(string lowestText, string highestText,
        out int lowest, out int highest, out string? error)
    {
        lowest = 0;
        highest = 0;
        if (!int.TryParse((lowestText ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out lowest) ||
            !int.TryParse((highestText ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out highest))
        {
            error = "Lütfen yalnızca tam sayı gir.";
            return false;
        }
        error = Validate(lowest, highest);
        return error == null;
    }

    /// <summary>
    /// Next 1-2-5 value above (direction &gt; 0) or below (direction &lt; 0) <paramref name="current"/>,
    /// kept within <see cref="MinAllowed"/>..<paramref name="most"/>. Off-ladder values snap to the neighbour.
    /// </summary>
    public static int Step(int current, int direction, int most = MaxAllowed)
    {
        var ladder = new List<int>();
        for (long scale = 1; scale <= most; scale *= 10)
            foreach (var m in Multipliers)
                if (m * scale <= most) ladder.Add((int)(m * scale));

        if (direction > 0)
        {
            foreach (var v in ladder) if (v > current) return v;
            return most;
        }
        for (var i = ladder.Count - 1; i >= 0; i--) if (ladder[i] < current) return ladder[i];
        return MinAllowed;
    }

    /// <summary>Index of the amount closest to <paramref name="amount"/>; the lower one on ties.</summary>
    public static int NearestIndex(int[] list, int amount)
    {
        if (list.Length == 0) throw new ArgumentException("List must not be empty.", nameof(list));
        var best = 0;
        for (var i = 1; i < list.Length; i++)
        {
            if (Math.Abs((long)list[i] - amount) < Math.Abs((long)list[best] - amount)) best = i;
        }
        return best;
    }
}
