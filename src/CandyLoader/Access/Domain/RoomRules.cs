#nullable enable
using System;
using System.Globalization;
using System.Text;

namespace CandyLoader.Access.Domain;

public enum BanSpan { Hour, Day, Forever }

/// <summary>The rules of keeping order in a room. They hold whatever a screen or a message says.</summary>
public static class RoomRules
{
    public const int MaxReason = 60, MaxNote = 60, MaxAnnouncement = 80;

    /// <summary>Only somebody strictly lower: never an equal, oneself or the admin.</summary>
    public static bool MayTarget(AccessCatalog catalog, string? actorRole, string? targetRole) =>
        catalog.RankOf(actorRole) < catalog.RankOf(targetRole);

    public static DateTime? Until(BanSpan span, DateTime nowUtc) => span switch
    {
        BanSpan.Hour => nowUtc.AddHours(1),
        BanSpan.Day => nowUtc.AddDays(1),
        _ => null,
    };

    /// <summary>One line of plain text: control, format and separator characters become spaces, the ends are trimmed.</summary>
    public static string Clean(string? text, int max)
    {
        var sb = new StringBuilder();
        foreach (char ch in text ?? "")
        {
            if (sb.Length > max * 4) break; // enough to fill max after trimming; a peer's text can be long
            var kind = char.GetUnicodeCategory(ch);
            sb.Append(kind is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator ? ' ' : ch);
        }
        string line = sb.ToString().Trim();
        if (line.Length <= max) return line;
        int cut = char.IsHighSurrogate(line[max - 1]) ? max - 1 : max;
        return line.Substring(0, cut).TrimEnd();
    }

    /// <summary>A person's SteamID64, as opposed to the address another transport gives.</summary>
    public static bool IsSteamId(string? text)
    {
        if (text == null || text.Length != 17 || !text.StartsWith("7656119", StringComparison.Ordinal)) return false;
        foreach (char ch in text)
            if (ch is < '0' or > '9') return false;
        return true;
    }
}
