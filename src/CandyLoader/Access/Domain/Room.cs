#nullable enable
using System;
using System.Collections.Generic;

namespace CandyLoader.Access.Domain;

public sealed record Warning(string Id, string Reason, string By, DateTime AtUtc, bool Seen);

/// <summary>
/// UserId is a user's public id. ById is the id of whoever banned, "" for the admin. UntilUtc null: until lifted.
/// Account is what the transport itself proved, never what the player claims; null when it proved nothing. It is
/// kept on the admin's computer only: do not show, log or send it.
/// </summary>
public sealed record Ban(string Id, string UserId, string Name, string Reason, string ById, string ByName,
    DateTime AtUtc, DateTime? UntilUtc, string? Account);

public enum AuditKind { People, Settings }

/// <summary>Who did what. AboutId is the user it was done to, or "".</summary>
public sealed record AuditEntry(DateTime AtUtc, string By, AuditKind Kind, string Text, string AboutId);

/// <summary>What the admin's host remembers about one user besides the role.</summary>
public sealed class PlayerRecord
{
    private readonly List<Warning> _warnings;

    public PlayerRecord(string userId, DateTime firstUtc, DateTime lastUtc, long seconds, string note, IEnumerable<Warning>? warnings = null,
        string? account = null)
    {
        UserId = userId;
        FirstUtc = firstUtc;
        LastUtc = lastUtc;
        Seconds = seconds;
        Note = note;
        Account = account;
        _warnings = new List<Warning>(warnings ?? Array.Empty<Warning>());
    }

    public string UserId { get; }
    /// <summary>default: known from before these records began.</summary>
    public DateTime FirstUtc { get; internal set; }
    public DateTime LastUtc { get; internal set; }
    public long Seconds { get; internal set; }
    /// <summary>For the admin's eyes only.</summary>
    public string Note { get; internal set; }
    /// <summary>The account the transport last proved for this user, as in Ban.</summary>
    public string? Account { get; internal set; }
    /// <summary>Oldest first.</summary>
    public IReadOnlyList<Warning> Warnings => _warnings;

    internal void Add(Warning warning, int most)
    {
        if (_warnings.Count >= most) _warnings.RemoveAt(0);
        _warnings.Add(warning);
    }

    internal bool See(string warningId)
    {
        int at = _warnings.FindIndex(w => !w.Seen && string.Equals(w.Id, warningId, StringComparison.Ordinal));
        if (at < 0) return false;
        _warnings[at] = _warnings[at] with { Seen = true };
        return true;
    }
}
