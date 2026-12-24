#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Access.Domain;

/// <summary>
/// The role-feature table: the catalog's defaults plus what the admin changed. Only changes are kept, so a feature
/// that arrives with an update starts from its default. Anything unknown is denied.
/// </summary>
public sealed class RoleFeatureTable
{
    private readonly AccessCatalog _catalog;
    private readonly Dictionary<(string Role, string Feature), bool> _changes = new();

    public RoleFeatureTable(AccessCatalog catalog) => _catalog = catalog;

    /// <summary>The admin's changes, unknown ids included: another version of the mod may know them.</summary>
    public IEnumerable<(string Role, string Feature, bool Allowed)> Changes =>
        _changes.Select(c => (c.Key.Role, c.Key.Feature, c.Value));

    public bool Allows(string? roleId, string? featureId)
    {
        if (featureId == null || !_catalog.HasFeature(featureId)) return false;
        if (roleId == _catalog.Admin.Id) return true;
        var role = _catalog.GuestRole(roleId);
        if (role == null || !_catalog.CanHold(role.Id, featureId)) return false;
        if (_catalog.Find(featureId)!.Needs is { } needed && !Allows(roleId, needed)) return false;
        return _changes.TryGetValue((role.Id, featureId), out bool allowed)
            ? allowed : role.DefaultFeatures.Contains(featureId);
    }

    /// <summary>
    /// False when nothing changed: the admin column is locked, and unknown roles and features are refused. Giving a
    /// feature gives what it needs; taking one takes what needs it, so it does not come back by itself later.
    /// </summary>
    public bool Set(string roleId, string featureId, bool allowed)
    {
        if (_catalog.GuestRole(roleId) == null || !_catalog.CanHold(roleId, featureId) ||
            Allows(roleId, featureId) == allowed) return false;
        foreach (var f in _catalog.Features)
            if (allowed ? _catalog.Find(featureId)!.Needs == f.Id : f.Needs == featureId) _changes[(roleId, f.Id)] = allowed;
        _changes[(roleId, featureId)] = allowed;
        return true;
    }

    /// <summary>Takes a stored change as it is.</summary>
    public void Restore(string roleId, string featureId, bool allowed) => _changes[(roleId, featureId)] = allowed;
}
