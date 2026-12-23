#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using CandyLoader.Logic.Net;

namespace CandyLoader.Logic;

/// <summary>What a slot-bets change did. Failed always comes with an error text.</summary>
public enum SlotChange { Failed, Applied, Unchanged, DefaultOnly, Requested, SessionOnly }

/// <summary>Which body the multiplayer tab shows.</summary>
public enum MultiplayerView { Menu, Host, GuestJoined, GuestConnecting, GuestVanilla, GuestRejected }

/// <summary>A status line with an explicit kind, so colours never depend on the wording.</summary>
public readonly record struct StatusLine(string Text, bool IsError)
{
    public static StatusLine Ok(string text) => new(text, false);
    public static StatusLine Error(string text) => new(text, true);
}

/// <summary>Panel decisions and Turkish texts. No game references.</summary>
public static class PanelText
{
    public static readonly StatusLine InMemory = StatusLine.Error("Oturumda uygulandı. İlk kayıt denemesi başarısız.");

    /// <summary>Which view to show. A host session wins; a guest session is told apart by its phase.</summary>
    public static MultiplayerView ViewFor(bool hasHost, bool hasClient, ClientPhase phase)
    {
        if (hasHost) return MultiplayerView.Host;
        if (!hasClient) return MultiplayerView.Menu;
        return phase switch
        {
            ClientPhase.Joined => MultiplayerView.GuestJoined,
            ClientPhase.VanillaHost => MultiplayerView.GuestVanilla,
            ClientPhase.Rejected => MultiplayerView.GuestRejected,
            _ => MultiplayerView.GuestConnecting,
        };
    }

    public static string HostHeader(string? world, bool crossPlayOpen) =>
        "Kumarhane: " + (string.IsNullOrEmpty(world) ? "?" : world) + " · Sunucu açık · Çapraz oyun: " +
        (crossPlayOpen ? "AÇIK" : "KAPALI");

    /// <summary>No host name: the guest cannot tell the host's player apart reliably (it showed its own name).</summary>
    public static string GuestHeader(string roleName) => "Rolün: " + roleName + " · Ayarlar sunucudan geliyor";

    /// <summary>What the player's screen says this player may do, in the table's own words.</summary>
    public static string Permissions(Func<string, bool> can)
    {
        var names = new List<string>();
        foreach (var f in ScheduleAccess.Catalog.Features)
            if (can(f.Id)) names.Add(f.Name);
        return names.Count == 0 ? "Şu an açık bir iznin yok." : "İzinlerin: " + string.Join(", ", names);
    }

    /// <summary>
    /// "1.000.000": whole amounts with dots for thousands. MelonLoader runs .NET in invariant-globalization mode
    /// (no tr-TR culture), so the separator is swapped by hand.
    /// </summary>
    public static string Amount(int amount) =>
        amount.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');

    public static string PingText(int rttMs) =>
        rttMs > 0 ? rttMs.ToString(CultureInfo.InvariantCulture) + " ms" : "—";

    /// <summary>"● name (platform)   role   ping ms". A guest that has not said Hello yet shows "bekliyor".</summary>
    public static string PlayerRow(string name, string platform, string roleName, int rttMs, bool accepted, bool isSelf = false)
    {
        string who = string.IsNullOrEmpty(name) ? "?" : name;
        string where = string.IsNullOrEmpty(platform) ? "" : " (" + platform + ")";
        string roleText = accepted ? roleName : "bekliyor";
        string ping = isSelf ? "—" : accepted ? PingText(rttMs) : "";
        return (accepted ? "● " : "○ ") + who + where + "   " + roleText + (ping.Length > 0 ? "   " + ping : "");
    }

    public static StatusLine ApplyStatus(SlotChange change, string? error) => change switch
    {
        SlotChange.Failed => StatusLine.Error(string.IsNullOrEmpty(error) ? "Değişiklik uygulanamadı." : error!),
        SlotChange.Applied => StatusLine.Ok("Kaydedildi."),
        SlotChange.SessionOnly => InMemory,
        SlotChange.Unchanged => StatusLine.Ok("Liste zaten böyle; ayar kaydedildi."),
        SlotChange.DefaultOnly => StatusLine.Ok("Yeni kayıtlar için kaydedildi."),
        _ => StatusLine.Ok(""), // Requested: the answer arrives later
    };

    public static StatusLine ResetStatus(SlotChange change, string? error) => change switch
    {
        SlotChange.Failed => StatusLine.Error(string.IsNullOrEmpty(error) ? "Değişiklik uygulanamadı." : error!),
        SlotChange.Applied => StatusLine.Ok("Oyunun kendi listesine dönüldü."),
        SlotChange.SessionOnly => InMemory,
        SlotChange.Unchanged => StatusLine.Ok("Zaten oyunun kendi listesi kullanılıyor."),
        SlotChange.DefaultOnly => StatusLine.Ok("Yeni kayıtlar için oyunun listesine dönüldü."),
        _ => StatusLine.Ok(""),
    };

    /// <summary>True when the list in force is the game's own list (then the preview must show it, not a ladder).</summary>
    public static bool IsGameList(IReadOnlyList<int>? current, IReadOnlyList<int>? gameDefaults)
    {
        if (current == null || gameDefaults == null || current.Count == 0 || current.Count != gameDefaults.Count) return false;
        for (int i = 0; i < current.Count; i++)
            if (current[i] != gameDefaults[i]) return false;
        return true;
    }

    /// <summary>The list the preview line shows: the game's own list while it is in force, else the built ladder.</summary>
    public static IReadOnlyList<int> PreviewList(int lowest, int highest, bool gameListInForce, IReadOnlyList<int>? gameDefaults) =>
        gameListInForce && gameDefaults != null && gameDefaults.Count > 0 ? gameDefaults : BetLadder.Build(lowest, highest);
}
