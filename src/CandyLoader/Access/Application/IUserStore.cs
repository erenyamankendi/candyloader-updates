#nullable enable
using System.Collections.Generic;

namespace CandyLoader.Access.Application;

public sealed record StoredUser(string Key, string Name, string RoleId);

public sealed record StoredGrant(string RoleId, string FeatureId, bool Allowed);

/// <summary>Everything the user system keeps between sessions.</summary>
public sealed record AccessData(string RealmId, IReadOnlyList<StoredUser> Users, IReadOnlyList<StoredGrant> Grants);

/// <summary>Where the users and the table are kept. A file today; an account server could replace it.</summary>
public interface IUserStore
{
    /// <summary>
    /// Null when there is nothing usable yet. Throws when the store exists but cannot be read now; the caller must
    /// then not start with empty data.
    /// </summary>
    AccessData? Load();

    /// <summary>Throws when the data could not be kept.</summary>
    void Save(AccessData data);

    /// <summary>True when Save must not be tried: changes only live in this session.</summary>
    bool ReadOnly { get; }

    /// <summary>True when what was kept before was damaged: nobody is recognised by their key.</summary>
    bool Lost { get; }
}
