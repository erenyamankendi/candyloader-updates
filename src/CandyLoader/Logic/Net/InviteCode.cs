#nullable enable
using System;
using System.Globalization;

namespace CandyLoader.Logic.Net;

public sealed record Invite(string Address, ushort Port, string Password);

/// <summary>
/// Invite code text: CANDY:&lt;address&gt;:&lt;port&gt;:&lt;6-digit password&gt;. IPv4 or host names only. No game references.
/// </summary>
public static class InviteCode
{
    private const string Tag = "CANDY:";
    public const string NotInviteError = "Panodaki metin bir davet kodu değil.";
    public const string Ipv6Error = "IPv6 adresleri desteklenmiyor; IPv4 adresi ya da alan adı kullan.";

    public static string Format(Invite i) => $"{Tag}{i.Address}:{i.Port.ToString(CultureInfo.InvariantCulture)}:{i.Password}";

    public static bool TryParse(string? text, out Invite? invite, out string? error)
    {
        invite = null;
        error = NotInviteError;
        if (text == null) return false;

        var s = text.Trim();
        if (!s.StartsWith(Tag, StringComparison.OrdinalIgnoreCase)) return false;

        var parts = s.Split(':');
        if (parts.Length > 4) { error = Ipv6Error; return false; }
        if (parts.Length != 4) return false;

        var address = parts[1];
        if (address.Length == 0) return false;
        foreach (var c in address)
            if (!(IsAsciiLetterOrDigit(c) || c == '.' || c == '-')) return false;

        var portText = parts[2];
        if (portText.Length == 0 || portText.Length > 5 || !AllAsciiDigits(portText)) return false;
        var port = int.Parse(portText, NumberStyles.None, CultureInfo.InvariantCulture);
        if (port < 1 || port > 65535) return false;

        var password = parts[3];
        if (password.Length != 6 || !AllAsciiDigits(password)) return false;

        invite = new Invite(address, (ushort)port, password);
        error = null;
        return true;
    }

    private static bool IsAsciiLetterOrDigit(char c) =>
        (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');

    private static bool AllAsciiDigits(string s)
    {
        foreach (var c in s) if (c < '0' || c > '9') return false;
        return true;
    }
}
