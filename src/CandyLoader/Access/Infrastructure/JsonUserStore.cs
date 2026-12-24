#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using CandyLoader.Files;
using CandyLoader.Access.Application;

namespace CandyLoader.Access.Infrastructure;

/// <summary>One JSON file per game installation. It holds user keys, so its content is never logged.</summary>
public sealed class JsonUserStore : IUserStore
{
    // Everything is nullable: the file can be edited by hand.
    private sealed class FileDto
    {
        public string? RealmId { get; set; }
        public List<UserDto?>? Users { get; set; }
        public List<GrantDto?>? Grants { get; set; }
    }

    private sealed class UserDto
    {
        public string? Key { get; set; }
        public string? Name { get; set; }
        public string? Role { get; set; }
    }

    private sealed class GrantDto
    {
        public string? Role { get; set; }
        public string? Feature { get; set; }
        public bool Allowed { get; set; }
    }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Action<string> _warn;

    public JsonUserStore(string path, Action<string> warn)
    {
        _path = path;
        _warn = warn;
    }

    public bool ReadOnly { get; private set; }
    public bool Lost { get; private set; }

    public AccessData? Load()
    {
        string? text = SafeFile.Read(_path);
        if (text == null) return null;
        var dto = Parse(text);
        if (dto == null)
        {
            Lost = true;
            ReadOnly = !SafeFile.SetAside(_path);
            _warn(ReadOnly
                ? "Kullanıcı dosyası bozuk ve ayrılamadı. Bu oturumda dosyaya yazılmayacak."
                : "Bozuk kullanıcı dosyası .bad olarak ayrıldı. Herkes varsayılan rolle başlıyor.");
            return null;
        }
        return new AccessData(dto.RealmId!,
            (dto.Users ?? new()).Where(u => !string.IsNullOrWhiteSpace(u?.Key))
                .Select(u => new StoredUser(u!.Key!, u.Name ?? "", u.Role ?? "")).ToList(),
            (dto.Grants ?? new()).Where(g => !string.IsNullOrEmpty(g?.Role) && !string.IsNullOrEmpty(g!.Feature))
                .Select(g => new StoredGrant(g!.Role!, g.Feature!, g.Allowed)).ToList());
    }

    private static FileDto? Parse(string text)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<FileDto>(text);
            return string.IsNullOrWhiteSpace(dto?.RealmId) ? null : dto;
        }
        catch (JsonException) { return null; }
    }

    public void Save(AccessData data) => SafeFile.WriteAtomic(_path, JsonSerializer.Serialize(new FileDto
    {
        RealmId = data.RealmId,
        Users = data.Users.Select(u => (UserDto?)new UserDto { Key = u.Key, Name = u.Name, Role = u.RoleId }).ToList(),
        Grants = data.Grants.Select(g => (GrantDto?)new GrantDto { Role = g.RoleId, Feature = g.FeatureId, Allowed = g.Allowed }).ToList(),
    }, Indented));
}
