#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Access.Domain;

/// <summary>
/// One thing a user may or may not do: a row of the role-feature table. OverOthers: it is done to lower roles, so the
/// lowest role can never have it. Needs: the feature it is useless without; a role has both or not this one.
/// </summary>
public sealed record Feature(string Id, string Name, bool OverOthers = false, string? Needs = null);

/// <summary>One column of the table, with the features it has until the admin changes them.</summary>
public sealed record RoleDefinition(string Id, string Name, params string[] DefaultFeatures);

/// <summary>
/// The roles and features one game offers. The game layer writes it; nothing here knows any game.
/// The admin role belongs to whoever runs the host: it has every feature and is never given to a guest.
/// </summary>
public sealed class AccessCatalog
{
    private readonly List<RoleDefinition> _roles;
    private readonly List<Feature> _features;

    public AccessCatalog(RoleDefinition admin, IEnumerable<RoleDefinition> guestRoles, string defaultRoleId, IEnumerable<Feature> features)
    {
        Admin = admin;
        _roles = guestRoles.ToList();
        _features = features.ToList();
        var roleIds = _roles.Select(r => r.Id).Append(admin.Id).ToList();
        if (roleIds.Any(string.IsNullOrWhiteSpace) || roleIds.Distinct(StringComparer.Ordinal).Count() != roleIds.Count)
            throw new ArgumentException("Role ids must be unique and not empty.");
        if (_features.Any(f => string.IsNullOrWhiteSpace(f.Id)) ||
            _features.Select(f => f.Id).Distinct(StringComparer.Ordinal).Count() != _features.Count)
            throw new ArgumentException("Feature ids must be unique and not empty.");
        if (_features.Any(f => f.Needs != null && (f.Needs == f.Id || Find(f.Needs)?.Needs != null || !HasFeature(f.Needs))))
            throw new ArgumentException("A feature needs an unknown one, or one that needs another.");
        if (_roles.SelectMany(r => r.DefaultFeatures).Any(f => !HasFeature(f)))
            throw new ArgumentException("A role names an unknown feature.");
        DefaultRole = GuestRole(defaultRoleId) ?? throw new ArgumentException("The default role must be a guest role.");
    }

    public RoleDefinition Admin { get; }
    /// <summary>What a new user gets, and what an unknown role in a file falls back to.</summary>
    public RoleDefinition DefaultRole { get; }
    /// <summary>The roles a guest can have, highest first. Never contains Admin.</summary>
    public IReadOnlyList<RoleDefinition> GuestRoles => _roles;
    public IReadOnlyList<Feature> Features => _features;

    public bool HasFeature(string? id) => Find(id) != null;
    public Feature? Find(string? id) => _features.Find(f => string.Equals(f.Id, id, StringComparison.Ordinal));

    /// <summary>0 for the admin, then the guest roles in their order. An unknown role ranks as the default one.</summary>
    public int RankOf(string? roleId) =>
        string.Equals(roleId, Admin.Id, StringComparison.Ordinal) ? 0 : _roles.IndexOf(GuestRole(roleId) ?? DefaultRole) + 1;

    /// <summary>Whether this role could ever have the feature.</summary>
    public bool CanHold(string? roleId, string? featureId) =>
        Find(featureId) is { } f && (!f.OverOthers || RankOf(roleId) < _roles.Count);

    public RoleDefinition? GuestRole(string? id) => _roles.Find(r => string.Equals(r.Id, id, StringComparison.Ordinal));

    /// <summary>The display name of any role id; an unknown one reads as the default role.</summary>
    public string RoleName(string? id) =>
        string.Equals(id, Admin.Id, StringComparison.Ordinal) ? Admin.Name : (GuestRole(id) ?? DefaultRole).Name;

    /// <summary>The guest role after this one, wrapping around.</summary>
    public RoleDefinition NextGuestRole(string? id) =>
        _roles[(_roles.FindIndex(r => string.Equals(r.Id, id, StringComparison.Ordinal)) + 1) % _roles.Count];
}
