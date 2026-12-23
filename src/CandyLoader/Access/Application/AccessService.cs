#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CandyLoader.Access.Domain;

namespace CandyLoader.Access.Application;

/// <summary>
/// The user system's use cases, run on the admin's host: signing in, asking "is this allowed?", and changing roles
/// and permissions. Not thread-safe. Changes stay pending until TrySave keeps them.
/// </summary>
public sealed class AccessService
{
    private const double RetrySeconds = 5;
    private const int MaxName = 64;

    private readonly IUserStore _store;
    private readonly Func<string> _newKey;
    private readonly RoleFeatureTable _table;
    private readonly Dictionary<string, User> _byKey = new(StringComparer.Ordinal);
    private double _retryAt;

    /// <param name="newKey">Makes an unguessable text: a user key or the realm id.</param>
    public AccessService(AccessCatalog catalog, IUserStore store, Func<string> newKey)
    {
        Catalog = catalog;
        _store = store;
        _newKey = newKey;
        _table = new RoleFeatureTable(catalog);
        var data = store.Load();
        RealmId = data?.RealmId ?? newKey();
        Pending = data == null;
        if (data == null) return;
        foreach (var u in data.Users) _byKey[u.Key] = new User(u.Key, u.Name, u.RoleId);
        foreach (var g in data.Grants) _table.Restore(g.RoleId, g.FeatureId, g.Allowed);
    }

    public AccessCatalog Catalog { get; }

    /// <summary>Names this installation to its guests, so they present the same key in all of the admin's worlds.</summary>
    public string RealmId { get; }

    public IReadOnlyCollection<User> Users => _byKey.Values;

    // ---- signing in ----

    /// <summary>A known key returns that user with its name refreshed; anything else becomes a new default user.</summary>
    public User SignIn(string? key, string name)
    {
        if (name.Length > MaxName) name = name.Substring(0, MaxName);
        if (!string.IsNullOrWhiteSpace(key) && _byKey.TryGetValue(key, out var known))
        {
            Rename(known.Key, name);
            return known;
        }
        var user = new User(_newKey(), name, Catalog.DefaultRole.Id);
        _byKey[user.Key] = user;
        Pending = true;
        return user;
    }

    /// <summary>False when nothing changed.</summary>
    public bool Rename(string key, string name)
    {
        if (name.Length > MaxName) name = name.Substring(0, MaxName);
        if (!_byKey.TryGetValue(key, out var user) || user.Name == name) return false;
        user.Name = name;
        return Pending = true;
    }

    // ---- questions ----

    /// <summary>The role in force. No key, an unknown role, or an admin written into the file by hand is the default.</summary>
    public RoleDefinition RoleOf(string? key) =>
        key != null && _byKey.TryGetValue(key, out var user) ? RoleOf(user) : Catalog.DefaultRole;

    public RoleDefinition RoleOf(User user) => Catalog.GuestRole(user.RoleId) ?? Catalog.DefaultRole;

    /// <summary>Whether a signed-in guest may use a feature. Unknown users and unknown features are refused.</summary>
    public bool Allows(string? key, string? featureId) =>
        key != null && _byKey.TryGetValue(key, out var user) && _table.Allows(RoleOf(user).Id, featureId);

    public bool RoleAllows(string roleId, string featureId) => _table.Allows(roleId, featureId);

    public IReadOnlyList<string> FeaturesOf(string roleId) =>
        Catalog.Features.Where(f => _table.Allows(roleId, f.Id)).Select(f => f.Id).ToList();

    public User? Find(string userId) =>
        _byKey.Values.FirstOrDefault(u => string.Equals(u.Id, userId, StringComparison.Ordinal));

    // ---- the admin's changes: false when nothing changed ----

    public bool AssignRole(string userId, string roleId)
    {
        var user = Find(userId);
        if (user == null || Catalog.GuestRole(roleId) == null || user.RoleId == roleId) return false;
        user.RoleId = roleId;
        return Pending = true;
    }

    public bool SetFeature(string roleId, string featureId, bool allowed) =>
        _table.Set(roleId, featureId, allowed) && (Pending = true);

    /// <summary>The user is a stranger next time: a new key and the default role.</summary>
    public bool Forget(string userId) =>
        Find(userId) is { } user && _byKey.Remove(user.Key) && (Pending = true);

    // ---- keeping it ----

    public bool Pending { get; private set; }

    public bool Due(double now) => Pending && !_store.ReadOnly && now >= _retryAt;

    public string? Warning => !Pending ? null : _store.ReadOnly
        ? "Kullanıcı dosyası korunuyor. Yetki değişiklikleri yalnızca bu oturumda geçerli."
        : "Kullanıcılar ve yetkiler kaydedilemedi. Yeniden denenecek.";

    /// <summary>True when nothing is left to save.</summary>
    public bool TrySave(double now, out Exception? failure)
    {
        failure = null;
        if (!Pending) return true;
        if (_store.ReadOnly) return false;
        _retryAt = now + RetrySeconds;
        try
        {
            _store.Save(new AccessData(RealmId,
                _byKey.Values.Select(u => new StoredUser(u.Key, u.Name, u.RoleId)).ToList(),
                _table.Changes.Select(c => new StoredGrant(c.Role, c.Feature, c.Allowed)).ToList()));
            Pending = false;
            return true;
        }
        catch (Exception e)
        {
            failure = e;
            return false;
        }
    }
}
