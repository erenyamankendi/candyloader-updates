#nullable enable
using System;
using System.Globalization;

namespace CandyLoader.Logic;

/// <summary>Immutable relative frequencies of the 13 slots. The encoded snapshot also identifies a quote.</summary>
public sealed class PlinkoOdds : IEquatable<PlinkoOdds>
{
    public const int MaxWeight = 10_000;
    private static readonly int[] Natural = {1,12,66,220,495,792,924,792,495,220,66,12,1};
    public static PlinkoOdds Default { get; } = new(Natural);
    private readonly int[] _weights;
    private readonly string _encoded;
    public int Total { get; }
    public int this[int index] => _weights[index];
    public bool IsDefault { get; }

    private PlinkoOdds(int[] copy)
    {
        _weights = copy;
        int total = 0;
        bool natural = true;
        for (int i = 0; i < copy.Length; ++i)
        {
            total += copy[i];
            natural &= copy[i] == Natural[i] * copy[0];
        }
        Total = total;
        IsDefault = natural;
        _encoded = string.Join(",", Array.ConvertAll(copy, n => n.ToString(CultureInfo.InvariantCulture)));
    }

    public static bool TryCreate(int[]? weights, out PlinkoOdds? odds)
    {
        odds = null;
        if (weights == null || weights.Length != Natural.Length) return false;
        var copy = (int[])weights.Clone();
        if (Array.Exists(copy, i => i < 0 || i > MaxWeight) || !Array.Exists(copy, i => i > 0)) return false;
        odds = copy.AsSpan().SequenceEqual(Natural) ? Default : new PlinkoOdds(copy);
        return true;
    }

    public string Encode() => _encoded;
    public bool Equals(PlinkoOdds? other) => other != null && _encoded == other._encoded;
    public override bool Equals(object? other) => Equals(other as PlinkoOdds);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(_encoded);

    public static bool TryDecode(string? value, out PlinkoOdds? odds)
    {
        odds = null;
        if (value == null || value.Length < 25 || value.Length > 77) return false;
        if (value == Default._encoded) { odds = Default; return true; }
        var parts = value.Split(',');
        if (parts.Length != Natural.Length) return false;
        var weights = new int[parts.Length];
        for (int i = 0; i < weights.Length; ++i)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out weights[i])) return false;
        if (!TryCreate(weights, out var parsed) || parsed == null || parsed._encoded != value) return false;
        odds = parsed;
        return true;
    }

    public double ReturnPercent(int bet)
    {
        if (bet < 1) return 0;
        long gross = 0;
        for (int i = 0; i < _weights.Length; ++i)
            gross += (long)_weights[i] * PlinkoNet.Win(bet, i);
        return 100.0 * gross / ((long)Total * bet);
    }

    /// <summary>Half-open ticket intervals. Zero weight slots cannot receive a ticket.</summary>
    internal int SlotForTicket(int ticket)
    {
        if ((uint)ticket >= (uint)Total) throw new ArgumentOutOfRangeException(nameof(ticket));
        for (int i = 0; i < _weights.Length; i++)
            if ((ticket -= _weights[i]) < 0) return i;
        throw new InvalidOperationException("Slot weight sum is inconsistent.");
    }

    internal string Draw(Func<int,int> nextInt)
    {
        Span<char> path = stackalloc char[PlinkoNet.Rows];
        if (IsDefault)
        {
            // Retain the original twelve independent equal-probability decisions.
            for (int i = 0; i < path.Length; i++)
                path[i] = (nextInt(2) & 1) == 1 ? PlinkoNet.Right : PlinkoNet.Left;
        }
        else
        {
            // Select the destination first. Uniformly permute exactly that many right steps.
            int right = SlotForTicket(nextInt(Total));
            for (int i = 0; i < path.Length; i++)
            {
                int remaining = path.Length - i;
                bool step = right == remaining || (right > 0 && nextInt(remaining) < right);
                path[i] = step ? PlinkoNet.Right : PlinkoNet.Left;
                if (step) --right;
            }
        }
        return new string(path);
    }
}
