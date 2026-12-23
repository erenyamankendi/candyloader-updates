#nullable enable
using System;
using System.Collections.Generic;

namespace CandyLoader.Logic.Net;

/// <summary>
/// Names, texts and bodies of keeping order in a room. They travel inside Action and Event under the module name
/// "room", which is in no module list: a version without it ignores the events, and Hello's Supports says who has it.
/// </summary>
public static class RoomNet
{
    public const string Id = "room";

    // Asked of the host
    public const string Warn = "warn", Kick = "kick", Ban = "ban", Unban = "unban", Announce = "announce", Seen = "seen";

    // Told to a guest. People and Bans only to those whose role has the matching right.
    public const string Warning = "warning", Notice = "notice", Leaving = "leaving", People = "people", Bans = "bans";

    public const string NotAllowed = "Bunu yapma yetkin yok.";
    public const string TooHigh = "Bu kişiyi yalnızca sahip yönetir.";
    public const string Unknown = "Bu kişi listede yok.";
    public const string NotHere = "Bu kişi artık odada değil.";
    public const string NoReason = "Önce sebep seç.";
    public const string NoText = "Önce mesaj yaz.";
    public const string NoSpan = "Önce süre seç.";
    public const string OldVersion = "Uyarıyı göremez, sürümü eski.";
    public const string AlreadyBanned = "Zaten yasaklı.";
    public const string NotYourBan = "Bu yasağı koyan kişi ya da sahip kaldırabilir.";
    public const string NoBan = "Bu yasak artık yok.";
    public const string LiftFirst = "Önce yasağı kaldır.";
    public const string TooFast = "Çok hızlısın, birkaç saniye bekle.";
    public const string WaitToAnnounce = "Yeni duyuru için biraz bekle.";
    public const string BadRequest = "Geçersiz istek.";

    public const int PageSize = 8;
}

/// <summary>Every request's fields in one body; each request reads its own. User is a public id, never a key.</summary>
public sealed class RoomRequest
{
    public string? User { get; set; }
    public string? Reason { get; set; }
    /// <summary>"hour", "day" or "forever".</summary>
    public string? Span { get; set; }
    public string? Ban { get; set; }
    public string? Text { get; set; }
    public string? Id { get; set; }
}

public sealed class WarningBody
{
    public string Id { get; set; } = "";
    public string Reason { get; set; } = "";
    public string By { get; set; } = "";
}

/// <summary>Notice and Leaving.</summary>
public sealed class NoticeBody
{
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>What the owner's and a manager's screens show of one user. No key, no account, no note.</summary>
public sealed class PersonItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public bool Online { get; set; }
    public string Platform { get; set; } = "";
    public int RttMs { get; set; }
    public DateTime FirstUtc { get; set; }
    public DateTime LastUtc { get; set; }
    public long Seconds { get; set; }
    public int Warnings { get; set; }
    /// <summary>The last warning was confirmed. True without warnings.</summary>
    public bool LastSeen { get; set; } = true;
    /// <summary>A ban would hold against this person's Steam account.</summary>
    public bool Steam { get; set; }
    /// <summary>Came with the invite code, so a new code keeps this person out.</summary>
    public bool Code { get; set; }
    /// <summary>Here with a version that cannot show a warning.</summary>
    public bool Old { get; set; }
}

public sealed class BanItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Reason { get; set; } = "";
    public string By { get; set; } = "";
    public DateTime? UntilUtc { get; set; }
    public bool MayLift { get; set; }
}

public sealed class PeoplePage
{
    public int Page { get; set; }
    public int Pages { get; set; }
    public string Owner { get; set; } = "";
    /// <summary>The public id of whoever this page was sent to.</summary>
    public string You { get; set; } = "";
    public List<PersonItem> Items { get; set; } = new();
}

public sealed class BansPage
{
    public int Page { get; set; }
    public int Pages { get; set; }
    public List<BanItem> Items { get; set; } = new();
}
