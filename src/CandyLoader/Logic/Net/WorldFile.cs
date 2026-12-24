#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace CandyLoader.Logic.Net;

/// <summary>Host world file: state entries with revisions plus member keys and roles. It is the host's own file.</summary>
public static class WorldFile
{
    // Everything is nullable: the file can be hand-edited or truncated.
    private sealed class FileDto
    {
        public List<StateEntry?>? State { get; set; }
        public List<MemberDto?>? Members { get; set; }
    }

    private sealed class MemberDto
    {
        public string? Key { get; set; }
        public Role Role { get; set; }
        public string? Name { get; set; }
        public string? PlayerCode { get; set; }
    }

    public static string NameFor(string loadedGameFolderPath)
    {
        var path = loadedGameFolderPath ?? "";
        string full;
        try { full = string.IsNullOrWhiteSpace(path) ? "" : Path.GetFullPath(path); }
        catch (Exception) { full = path; }

        var trimmed = full.TrimEnd('\\', '/');
        var normalized = trimmed.ToLowerInvariant().Replace('\\', '/');
        var cut = trimmed.LastIndexOfAny(new[] { '\\', '/' });
        var folder = (cut >= 0 ? trimmed.Substring(cut + 1) : trimmed).ToLowerInvariant();
        if (folder.EndsWith(":")) folder = ""; // a drive root has no folder name
        foreach (var bad in Path.GetInvalidFileNameChars()) folder = folder.Replace(bad, '_');
        if (string.IsNullOrWhiteSpace(folder)) folder = "world";

        byte[] hash;
        using (var sha = SHA256.Create()) hash = sha.ComputeHash(Encoding.UTF8.GetBytes(normalized));
        var hex = Convert.ToHexString(hash).Substring(0, 8).ToLowerInvariant();
        return folder + "_" + hex + ".json";
    }

    public static string Serialize(WorldState s, MemberRegistry m)
    {
        var dto = new FileDto
        {
            State = s.Snapshot().Select(e => (StateEntry?)e).ToList(),
            Members = m.All.Select(x => (MemberDto?)new MemberDto
            {
                Key = x.Key, Role = x.Role, Name = x.Name, PlayerCode = x.PlayerCode,
            }).ToList(),
        };
        return Json.Write(dto);
    }

    /// <summary>False on bad JSON, with empty outputs. Null parts of a valid file are skipped. Never throws.</summary>
    public static bool TryDeserialize(string json, out WorldState s, out MemberRegistry m)
    {
        s = new WorldState();
        m = new MemberRegistry();
        if (!Json.TryRead<FileDto>(json ?? "", out var dto) || dto == null) return false;

        var state = new WorldState();
        var members = new MemberRegistry();
        foreach (var e in dto.State ?? new List<StateEntry?>())
        {
            if (e == null || string.IsNullOrEmpty(e.Key)) continue;
            state.Restore(new StateEntry(e.Key, e.Rev, e.Value ?? ""));
        }
        foreach (var d in dto.Members ?? new List<MemberDto?>())
        {
            if (d == null || string.IsNullOrWhiteSpace(d.Key)) continue;
            // Owner is the host and is never stored for a guest; a hand-edited Owner becomes Player.
            var role = d.Role == Role.Manager ? Role.Manager : Role.Player;
            members.Restore(new Member { Key = d.Key!, Role = role, Name = d.Name ?? "", PlayerCode = d.PlayerCode ?? "" });
        }
        s = state;
        m = members;
        return true;
    }
}
