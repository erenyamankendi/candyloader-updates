using CandyLoader.Access.Application;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;

namespace CandyLoader.Tests;

/// <summary>Schedule I's own table over a store in memory.</summary>
internal static class TestAccess
{
    public const string Admin = ScheduleAccess.AdminRole;
    public const string Manager = ScheduleAccess.ManagerRole;
    public const string Player = ScheduleAccess.PlayerRole;

    public static AccessService New(string realm = "realm", Func<string>? newKey = null) =>
        new(ScheduleAccess.Catalog, new MemoryStore { Data = new AccessData(realm, Array.Empty<StoredUser>(), Array.Empty<StoredGrant>()) },
            newKey ?? (() => Guid.NewGuid().ToString("N")));

    public static RoomService Room() => new(new MemoryRoomStore(), () => DateTime.UtcNow, () => Guid.NewGuid().ToString("N"));

    /// <summary>By connection, as most session tests think of a guest.</summary>
    public static IReadOnlyList<HostCommand> SetRole(this HostSession host, int connId, string roleId) =>
        host.UserIdOf(connId) is { } id ? host.AssignRole(id, roleId) : Array.Empty<HostCommand>();
}
