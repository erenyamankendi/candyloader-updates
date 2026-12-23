#nullable enable
using System;
using System.Security.Cryptography;
using System.Text;

namespace CandyLoader.Access.Domain;

/// <summary>
/// Somebody the admin's host knows. The key is a secret between the host and that user: never show or log it.
/// Screens and commands use Id. The name is what the player calls itself, not proof of who it is.
/// Deliberately not a record: a record's ToString would print the key.
/// </summary>
public sealed class User
{
    public User(string key, string name, string roleId)
    {
        Key = key;
        Name = name;
        RoleId = roleId;
        Id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).Substring(0, 12).ToLowerInvariant();
    }

    public string Key { get; }
    public string Id { get; }
    public string Name { get; internal set; }
    /// <summary>As stored. It may be unknown here; ask AccessService for the role in force.</summary>
    public string RoleId { get; internal set; }
}
