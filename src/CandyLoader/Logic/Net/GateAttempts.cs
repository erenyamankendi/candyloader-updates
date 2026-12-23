#nullable enable
using System.Collections.Generic;

namespace CandyLoader.Logic.Net;

/// <summary>
/// Counts IP-gate connections that ended without a valid invite password: a modless kick, a wrong-password reject or
/// the 120 s no-spawn kick. Such a connection has loaded the world before it is removed, so Limit endings within
/// WindowSeconds close the gate. The clock is passed in; no game references. Not thread-safe.
/// </summary>
public sealed class GateAttempts
{
    public const int Limit = 5;
    public const double WindowSeconds = 600;
    public const string ClosedNote = "Çapraz oyun kapatıldı: şifresiz bağlantı denemeleri.";

    private readonly Queue<double> _endings = new();

    /// <summary>
    /// Records one ending. A platform guest (viaIpGate false) never counts. An ending more than WindowSeconds old falls
    /// out. True when this is the Limit-th ending in the window: the gate must close, and the count starts over.
    /// </summary>
    public bool Record(bool viaIpGate, double now)
    {
        if (!viaIpGate) return false;
        while (_endings.Count > 0 && now - _endings.Peek() > WindowSeconds) _endings.Dequeue();
        _endings.Enqueue(now);
        if (_endings.Count < Limit) return false;
        _endings.Clear();
        return true;
    }

    /// <summary>The gate was opened again: earlier endings no longer count.</summary>
    public void Reset() => _endings.Clear();
}
