#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Logic.Net;

/// <summary>Host-side authoritative state: keyed values, each with a revision that only goes up.</summary>
public sealed class WorldState
{
    private readonly Dictionary<string, StateEntry> _entries = new(StringComparer.Ordinal);

    public StateEntry? Get(string key) => _entries.TryGetValue(key, out var e) ? e : null;

    /// <summary>First set gives rev 1, each change adds 1. The same value changes nothing.</summary>
    public (StateEntry Entry, bool Changed) Set(string key, string value)
    {
        if (_entries.TryGetValue(key, out var old))
        {
            if (string.Equals(old.Value, value, StringComparison.Ordinal)) return (old, false);
            var next = new StateEntry(key, old.Rev + 1, value);
            _entries[key] = next;
            return (next, true);
        }
        var first = new StateEntry(key, 1, value);
        _entries[key] = first;
        return (first, true);
    }

    public IReadOnlyList<StateEntry> Snapshot() =>
        _entries.Values.OrderBy(e => e.Key, StringComparer.Ordinal).ToList();

    /// <summary>Loads a stored entry verbatim. Used only by WorldFile; a lower rev never replaces a higher one.</summary>
    public void Restore(StateEntry e)
    {
        if (_entries.TryGetValue(e.Key, out var old) && old.Rev >= e.Rev) return;
        _entries[e.Key] = e;
    }
}

/// <summary>Guest-side copy of the host state. Only a strictly newer revision is accepted.</summary>
public sealed class ClientStateView
{
    private readonly Dictionary<string, StateEntry> _entries = new(StringComparer.Ordinal);

    public bool Apply(StateEntry e)
    {
        if (_entries.TryGetValue(e.Key, out var old) && e.Rev <= old.Rev) return false;
        _entries[e.Key] = e;
        return true;
    }

    public string? Value(string key) => _entries.TryGetValue(key, out var e) ? e.Value : null;

    public void Clear() => _entries.Clear();
}
