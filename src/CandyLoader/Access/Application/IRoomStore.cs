#nullable enable
using System.Collections.Generic;
using CandyLoader.Access.Domain;

namespace CandyLoader.Access.Application;

public sealed record RoomData(IReadOnlyList<PlayerRecord> People, IReadOnlyList<Ban> Bans);

/// <summary>Where the room's memory is kept: people and bans, and the log of what was done.</summary>
public interface IRoomStore
{
    /// <summary>Null when there is nothing usable. Throws when it exists but cannot be read now: do not start empty then.</summary>
    RoomData? Load();
    void Save(RoomData data);
    /// <summary>Oldest first. Unreadable lines are left out.</summary>
    IReadOnlyList<AuditEntry> LoadAudit();
    /// <summary>All of them or, when it throws, none.</summary>
    void AppendAudit(IReadOnlyList<AuditEntry> entries);
    /// <summary>True when Save must not be tried.</summary>
    bool ReadOnly { get; }
    /// <summary>
    /// Which bans are no longer in force because a file was damaged, in the admin's words, or null. Kept between
    /// sessions until the admin has confirmed it: setting null does that.
    /// </summary>
    string? Loss { get; set; }
}
