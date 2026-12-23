#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Logic.Net;

/// <summary>One host-authoritative state key a module owns.</summary>
public sealed class StateKeySpec
{
    public string Key { get; set; } = "";
    public string DefaultValue { get; set; } = "";
    /// <summary>The feature a guest needs to change the key through a request. Empty: no guest may. The host always may.</summary>
    public string EditFeature { get; set; } = "";
    /// <summary>
    /// Returns the Turkish error text, or null when the value is valid. Gets a non-null value from an untrusted
    /// peer. It should not throw; if it does, HostSession changes nothing, answers "Sunucuda hata oluştu."
    /// and logs the exception.
    /// </summary>
    public Func<string, string?> Validate { get; set; } = _ => null;
    /// <summary>What the owner's log says about a new, valid value. It must not throw.</summary>
    public Func<string, string>? Describe { get; set; }
}

/// <summary>
/// Who runs an action and with what. MemberKey is "" for the host's own actions (RoleId is then the admin's).
/// The key is for the module's own bookkeeping; it must never be put into state, events or log lines.
/// </summary>
public sealed record ActionContext(string MemberKey, string RoleId, string Data, WorldState State);

/// <summary>What an action did. With Error set, nothing else is applied.</summary>
public sealed class ActionOutcome
{
    public string? Error { get; set; }
    /// <summary>Events for every accepted guest and the host.</summary>
    public List<EventBody> Broadcast { get; set; } = new();
    /// <summary>Events only for whoever ran the action.</summary>
    public List<EventBody> ToSender { get; set; } = new();
    public List<(string Key, string Value)> StateChanges { get; set; } = new();
}

/// <summary>
/// A game-time action. Handle runs on the host only. It reads WorldState but returns its changes in the outcome
/// instead of setting them, so they reach every guest. Data comes from an untrusted peer. Handle should not
/// throw; if it does, HostSession applies nothing, answers "Sunucuda hata oluştu." and logs the exception.
/// </summary>
public sealed class ActionSpec
{
    public string Name { get; set; } = "";
    /// <summary>The feature a guest needs to run the action. Empty: no guest may. The host always may.</summary>
    public string Feature { get; set; } = "";
    public Func<ActionContext, ActionOutcome> Handle { get; set; } = _ => new ActionOutcome();
}

public sealed class ModuleSpec
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int Version { get; set; }
    public List<StateKeySpec> Keys { get; set; } = new();
    public List<ActionSpec> Actions { get; set; } = new();
}

/// <summary>The modules this CandyLoader carries. Lookups are ordinal; the first match wins.</summary>
public sealed class ModuleSet
{
    private readonly List<ModuleSpec> _modules;

    public ModuleSet(IEnumerable<ModuleSpec> modules) => _modules = modules.ToList();

    public Dictionary<string, int> Versions()
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var m in _modules) d[m.Id] = m.Version;
        return d;
    }

    public Dictionary<string, string> Names()
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var m in _modules) d[m.Id] = m.DisplayName;
        return d;
    }

    public StateKeySpec? FindKey(string key)
    {
        foreach (var m in _modules)
            foreach (var k in m.Keys)
                if (string.Equals(k.Key, key, StringComparison.Ordinal)) return k;
        return null;
    }

    public ActionSpec? FindAction(string module, string name)
    {
        foreach (var m in _modules)
        {
            if (!string.Equals(m.Id, module, StringComparison.Ordinal)) continue;
            foreach (var a in m.Actions)
                if (string.Equals(a.Name, name, StringComparison.Ordinal)) return a;
        }
        return null;
    }

    /// <summary>Sets every key the state does not have yet to its default (rev 1). Existing keys are kept.</summary>
    public void SeedDefaults(WorldState s)
    {
        foreach (var m in _modules)
            foreach (var k in m.Keys)
                if (s.Get(k.Key) == null) s.Set(k.Key, k.DefaultValue);
    }
}
