#nullable enable
using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace CandyLoader.Logic.Net;

/// <summary>Roles as world files of protocol 1 stored them. They are kept, but grant nothing: see CandyLoader.Access.</summary>
public enum Role { Player = 0, Manager = 1, Owner = 2 }

public sealed class Member
{
    public string Key { get; set; } = "";
    public Role Role { get; set; } = Role.Player;
    public string Name { get; set; } = "";
    public string PlayerCode { get; set; } = "";
}

/// <summary>
/// The member list of a world file. Since protocol 2 users live in users.json (CandyLoader.Access); this list is only
/// read and written back, so an older CandyLoader finds its file as it left it.
/// </summary>
public sealed class MemberRegistry
{
    private readonly Dictionary<string, Member> _members = new(StringComparer.Ordinal);

    public IReadOnlyCollection<Member> All => _members.Values;

    /// <summary>A known key returns that member with name and code refreshed; anything else becomes a new Player.</summary>
    public Member Admit(string? presentedKey, string name, string playerCode, Func<string> newKey)
    {
        if (!string.IsNullOrWhiteSpace(presentedKey) && _members.TryGetValue(presentedKey!, out var known))
        {
            known.Name = name;
            known.PlayerCode = playerCode;
            return known;
        }
        var m = new Member { Key = newKey(), Role = Role.Player, Name = name, PlayerCode = playerCode };
        _members[m.Key] = m;
        return m;
    }

    /// <summary>False for an unknown key or for Owner (the host is the only Owner).</summary>
    public bool TrySetRole(string key, Role role)
    {
        if (role == Role.Owner || !_members.TryGetValue(key, out var m)) return false;
        m.Role = role;
        return true;
    }

    public Role RoleOf(string? key) =>
        key != null && _members.TryGetValue(key, out var m) ? m.Role : Role.Player;

    /// <summary>Loads a stored member verbatim. Used only by WorldFile.</summary>
    internal void Restore(Member m) => _members[m.Key] = m;
}

public static class Keys
{
    public static string NewMemberKey()
    {
        var bytes = new byte[16];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string NewInvitePassword() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
}
