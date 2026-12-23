#nullable enable
using System;
using System.Collections.Generic;

namespace CandyLoader.Logic;

/// <summary>
/// The house's own book for this session: what every decided Plinko round brought in or cost. In memory only; it
/// takes no part in the network protocol and never decides anything. Main thread only. No game references.
/// </summary>
public sealed class HouseLedger
{
    /// <summary>One round from the house's side: HouseNet is the stake minus the payout.</summary>
    public readonly record struct Round(string Who, int Stake, int HouseNet);

    public const int Kept = 5;
    private readonly List<Round> _recent = new(Kept + 1);

    /// <summary>Newest first, at most Kept.</summary>
    public IReadOnlyList<Round> Recent => _recent;
    public long Net { get; private set; }
    /// <summary>Grows with every change, so a screen can tell whether it is out of date.</summary>
    public int Revision { get; private set; }

    public void Add(string who, int stake, int payout)
    {
        if (stake < 1 || payout < 0) return;
        int net = (int)Math.Clamp((long)stake - payout, int.MinValue, int.MaxValue);
        Net += net;
        _recent.Insert(0, new Round(who, stake, net));
        if (_recent.Count > Kept) _recent.RemoveAt(Kept);
        Revision++;
    }

    public void Reset()
    {
        _recent.Clear();
        Net = 0;
        Revision++;
    }
}
