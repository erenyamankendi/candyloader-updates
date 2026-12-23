#nullable enable
using System;
using System.Collections.Generic;

namespace CandyLoader.Logic.Net;

/// <summary>
/// What the host requires of a guest. ModuleNames maps module id to its display name. InvitePassword is null while the
/// IP gate is closed. PlayerLimit is the game's player limit, the host included; 0 when unknown.
/// </summary>
public sealed record ServerFacts(
    int Protocol,
    string GameVersion,
    IReadOnlyDictionary<string, int> Modules,
    IReadOnlyDictionary<string, string> ModuleNames,
    string? InvitePassword,
    int PlayerLimit = 0);

public static class HandshakeRules
{
    public const string WrongPassword = "Davet şifresi yanlış ya da süresi geçmiş.";
    public const string Full = "Sunucu dolu.";

    /// <summary>
    /// Whether the world has no room for one more remote player: the player limit counts the host, so at most
    /// playerLimit - 1 remote clients. otherRemoteClients counts every other remote connection, platform or IP.
    /// A limit of 0 or less is unknown and never full.
    /// </summary>
    public static bool ServerFull(int otherRemoteClients, int playerLimit) =>
        playerLimit > 0 && otherRemoteClients >= playerLimit - 1;

    /// <summary>
    /// Two game versions play together when they are equal up to the trailing build number: "0.4.8f8" and "0.4.8f10"
    /// match, "0.4.7f12" and "0.4.8f8" do not. Steam's beta branch and the Game Pass build get hotfix builds at
    /// different times; f8 and f10 were checked to have the same 2440 network calls (2026-12-20). A version that
    /// does not look like "digits and dots, then f, then digits" only matches itself.
    /// </summary>
    public static bool SameGameVersion(string? a, string? b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal)) return true;
        var x = Release(a);
        return x != null && string.Equals(x, Release(b), StringComparison.Ordinal);
    }

    /// <summary>"0.4.8f10" gives "0.4.8"; null when the text is not in that shape.</summary>
    private static string? Release(string? version)
    {
        if (string.IsNullOrEmpty(version)) return null;
        int f = version.LastIndexOf('f');
        if (f <= 0 || f == version.Length - 1) return null;
        for (int i = f + 1; i < version.Length; i++)
            if (version[i] < '0' || version[i] > '9') return null;
        for (int i = 0; i < f; i++)
            if ((version[i] < '0' || version[i] > '9') && version[i] != '.') return null;
        return version.Substring(0, f);
    }

    /// <summary>
    /// Returns the Turkish reject reason, or null when the guest is accepted. First failure wins:
    /// protocol, game version, server modules (ordinal id order), extra guest modules (ordinal id order),
    /// then, only via the IP gate, the invite password and a full world (ServerFull with otherRemoteClients).
    /// The platform gate's guests are the game's own to count. Never throws on a malformed hello.
    /// </summary>
    public static string? RejectReason(HelloBody hello, ServerFacts server, bool viaIpGate, int otherRemoteClients = 0)
    {
        if (hello.Protocol != server.Protocol)
            return $"CandyNet sürümü uyuşmuyor: sen {hello.Protocol}, sunucu {server.Protocol}. Modhane'den güncelle.";

        if (!SameGameVersion(hello.GameVersion, server.GameVersion))
        {
            var msg = $"Sürüm uyuşmuyor: sen {hello.GameVersion}, sunucu {server.GameVersion}. İki taraf aynı oyun sürümünde olmalı.";
            if (hello.Platform == "Steam") msg += " (Steam'de: Özellikler → Betalar)";
            return msg;
        }

        var guest = hello.Modules ?? new Dictionary<string, int>();

        var serverIds = new List<string>(server.Modules.Keys);
        serverIds.Sort(StringComparer.Ordinal);
        foreach (var id in serverIds)
        {
            var name = server.ModuleNames.TryGetValue(id, out var n) ? n : id;
            var wanted = server.Modules[id];
            if (!guest.TryGetValue(id, out var have))
                return $"Sunucu {name} modülünü istiyor, sende yok. Modhane'den güncelle.";
            if (have != wanted)
                return $"Sunucu {name} v{wanted} istiyor, sende v{have}. Modhane'den güncelle.";
        }

        var guestIds = new List<string>(guest.Keys);
        guestIds.Sort(StringComparer.Ordinal);
        foreach (var id in guestIds)
        {
            if (!server.Modules.ContainsKey(id))
                return $"Sende sunucuda olmayan {id} modülü var. Sunucuyla aynı CandyLoader sürümünü kur.";
        }

        if (viaIpGate &&
            (server.InvitePassword == null ||
             !string.Equals(hello.InvitePassword, server.InvitePassword, StringComparison.Ordinal)))
            return WrongPassword;

        if (viaIpGate && ServerFull(otherRemoteClients, server.PlayerLimit))
            return Full;

        return null;
    }
}
