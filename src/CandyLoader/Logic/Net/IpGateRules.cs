#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace CandyLoader.Logic.Net;

/// <summary>
/// Pure decisions for the IP gate: reading a host:port text, ordering local addresses, telling gate guests apart and
/// telling the gate's own listener events apart. No game references.
/// </summary>
public static class IpGateRules
{
    public const string HostPortError = "Panodaki metin adres:port biçiminde değil.";

    /// <summary>
    /// Reads "host:port", e.g. a playit.gg tunnel address. Surrounding whitespace is ignored. The host follows the
    /// invite code's rules (ASCII letters, digits, '.' and '-'); the port is 1..65535 in ASCII digits. More than one
    /// colon gets the invite code's IPv6 message, except a URL ("://") or an invite code ("CANDY:"), which get
    /// HostPortError like any other text.
    /// </summary>
    public static bool TryParseHostPort(string? text, out string host, out ushort port, out string? error)
    {
        host = "";
        port = 0;
        error = HostPortError;
        if (text == null) return false;

        var s = text.Trim();
        if (s.Contains("://", StringComparison.Ordinal) || s.StartsWith("CANDY:", StringComparison.OrdinalIgnoreCase))
            return false;

        var parts = s.Split(':');
        if (parts.Length > 2) { error = InviteCode.Ipv6Error; return false; }
        if (parts.Length != 2) return false;

        var address = parts[0];
        if (address.Length == 0) return false;
        foreach (var c in address)
            if (!(IsAsciiLetterOrDigit(c) || c == '.' || c == '-')) return false;

        var portText = parts[1];
        if (portText.Length == 0 || portText.Length > 5) return false;
        foreach (var c in portText)
            if (c < '0' || c > '9') return false;
        var value = int.Parse(portText, NumberStyles.None, CultureInfo.InvariantCulture);
        if (value < 1 || value > 65535) return false;

        host = address;
        port = (ushort)value;
        error = null;
        return true;
    }

    /// <summary>
    /// The addresses worth offering in an invite, as text: IPv4 only, without loopback (127/8), link-local
    /// (169.254/16) or 0/8, each once. Tailscale's range 100.64.0.0/10 comes first; the others keep their order.
    /// </summary>
    public static IReadOnlyList<string> OrderLocalAddresses(IEnumerable<IPAddress?> addresses)
    {
        var tailscale = new List<string>();
        var other = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in addresses)
        {
            if (a == null || a.AddressFamily != AddressFamily.InterNetwork) continue;
            var b = a.GetAddressBytes();
            if (b[0] == 0 || b[0] == 127 || (b[0] == 169 && b[1] == 254)) continue;
            var text = a.ToString();
            if (!seen.Add(text)) continue;
            bool isTailscale = b[0] == 100 && (b[1] & 0xC0) == 0x40;
            (isTailscale ? tailscale : other).Add(text);
        }
        tailscale.AddRange(other);
        return tailscale;
    }

    /// <summary>
    /// Whether a host-side connection must be treated as arriving through the IP gate, so it must present the
    /// invite password. A connection is let off only when the answer is certain:
    /// - the lookup faulted, or no Tugboat was found: true while the gate is open (fail closed), false while closed;
    /// - Tugboat is not listening: false (nobody can arrive through it);
    /// - Tugboat listens but the connection's transport is unknown: true;
    /// - otherwise: whether the connection's transport index is Tugboat's.
    /// </summary>
    public static bool ViaIpGate(bool gateOpen, bool tugboatFound, bool tugboatStopped, bool lookupOk,
        int transportIndex, int tugboatIndex, bool faulted)
    {
        if (faulted || !tugboatFound) return gateOpen;
        if (tugboatStopped) return false;
        if (!lookupOk) return true;
        return transportIndex == tugboatIndex;
    }

    /// <summary>
    /// How long after the gate asks its listener to stop that listener's Stopped still counts as the gate's own.
    /// Tugboat stops on a worker thread and reports Stopped on a later frame (about a second in the game).
    /// </summary>
    public const long StopGraceMs = 10_000;

    /// <summary>
    /// Whether FishNet's DefaultScene must skip its reaction to one server connection-state change. That reaction
    /// loads the offline (menu) scene on any transport's Stopped, even while another transport still runs the world.
    /// It is skipped only for the Stopped of the Tugboat server run the gate started (runIndex, -1 when the gate owns
    /// no run). Everything else runs as the game would: a fault, an unknown index, another transport's event, any
    /// state but Stopped, or a Stopped that comes more than StopGraceMs after the gate asked its run to stop
    /// (stopAskedMs, -1 while it has not; a run that stops by itself stays the gate's until its Stopped is seen).
    /// </summary>
    public static bool SkipOfflineScene(bool faulted, int eventIndex, bool eventStopped, int runIndex,
        long stopAskedMs, long nowMs)
    {
        if (faulted || runIndex < 0 || eventIndex < 0) return false;
        if (eventIndex != runIndex || !eventStopped) return false;
        return !Overdue(stopAskedMs, nowMs);
    }

    /// <summary>
    /// Whether the gate's record of its Tugboat server run can be dropped, so no later event is taken for its own:
    /// the state could not be read; no Tugboat is at the run's index; the listener reads Stopped (its Stopped has
    /// then been reported already); or the gate asked it to stop more than StopGraceMs ago.
    /// </summary>
    public static bool GateRunOver(bool faulted, bool tugboatFound, bool tugboatStopped, long stopAskedMs, long nowMs) =>
        faulted || !tugboatFound || tugboatStopped || Overdue(stopAskedMs, nowMs);

    private static bool Overdue(long stopAskedMs, long nowMs) => stopAskedMs >= 0 && nowMs - stopAskedMs > StopGraceMs;

    /// <summary>
    /// The length the game's HostAuthenticator gives its host hash when a server transport reports Started (0x19 in
    /// both the Steam and the Game Pass build). On every other state, of any transport, it empties the hash.
    /// </summary>
    public const int HostHashLength = 25;

    public enum HostHashStep { Leave, Reseed, Unsafe }

    /// <summary>
    /// What to do right after HostAuthenticator emptied its host hash for one server connection-state change.
    /// Reseed only for a change of the gate's own Tugboat run (eventIndex == runIndex, any state but Started) while
    /// another server transport still reads Started, so the world goes on with a hash as it would without the gate.
    /// Leave it as the game left it when the gate has no run (runIndex -1), for another transport's change, for
    /// Started (the game seeds it itself), and when no other server runs (the whole server is stopping).
    /// Unsafe when the gate has a run but the change's index is unknown, or it is the run's and whether another
    /// server runs could not be read (faulted): the gate must then not open again.
    /// </summary>
    public static HostHashStep AfterHostHashReset(bool faulted, int eventIndex, bool eventStarted, int runIndex,
        bool otherServerStarted)
    {
        if (runIndex < 0) return HostHashStep.Leave;
        if (eventIndex < 0) return HostHashStep.Unsafe;
        if (eventIndex != runIndex || eventStarted) return HostHashStep.Leave;
        if (faulted) return HostHashStep.Unsafe;
        return otherServerStarted ? HostHashStep.Reseed : HostHashStep.Leave;
    }

    /// <summary>Whether a host hash read back after a reseed is what the game makes: HostHashLength characters.</summary>
    public static bool HostHashSeeded(string? hash) => hash != null && hash.Length == HostHashLength;

    private static bool IsAsciiLetterOrDigit(char c) =>
        (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
}
