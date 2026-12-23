using System.Linq;
using System.Net;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class IpGateRulesTests
{
    private const string HostPort = "Panodaki metin adres:port biçiminde değil.";
    private const string Ipv6 = "IPv6 adresleri desteklenmiyor; IPv4 adresi ya da alan adı kullan.";

    [Theory]
    [InlineData("203.0.113.16:12345", "203.0.113.16", 12345)]
    [InlineData("  favorite-cat.gl.at.ply.gg:4567\r\n", "favorite-cat.gl.at.ply.gg", 4567)]
    [InlineData("Example.COM:65535", "Example.COM", 65535)]
    [InlineData("a:1", "a", 1)]
    public void Parses_host_and_port(string text, string host, int port)
    {
        Assert.True(IpGateRules.TryParseHostPort(text, out var h, out var p, out var error));
        Assert.Null(error);
        Assert.Equal(host, h);
        Assert.Equal(port, p);
    }

    [Theory]
    [InlineData(null, HostPort)]
    [InlineData("", HostPort)]
    [InlineData("   ", HostPort)]
    [InlineData("host", HostPort)]
    [InlineData("host:", HostPort)]
    [InlineData(":27777", HostPort)]
    [InlineData("host:0", HostPort)]
    [InlineData("host:65536", HostPort)]
    [InlineData("host:70000", HostPort)]
    [InlineData("host:123456", HostPort)]
    [InlineData("host:+80", HostPort)]
    [InlineData("host:-1", HostPort)]
    [InlineData("host:8 0", HostPort)]
    [InlineData("host:٤٥", HostPort)]
    [InlineData("ho st:80", HostPort)]
    [InlineData("bad_host:80", HostPort)]
    [InlineData("https://example.com:443", HostPort)]
    [InlineData("udp://1.2.3.4:27777", HostPort)]
    [InlineData("CANDY:1.2.3.4:27777:123456", HostPort)]
    [InlineData(" candy:abc.ply.gg:41234:000123", HostPort)]
    [InlineData("[::1]:27777", Ipv6)]
    [InlineData("fe80::1", Ipv6)]
    [InlineData("2001:db8::1:27777", Ipv6)]
    public void Rejects_bad_text_with_exact_message(string? text, string expected)
    {
        Assert.False(IpGateRules.TryParseHostPort(text, out var host, out var port, out var error));
        Assert.Equal(expected, error);
        Assert.Equal("", host);
        Assert.Equal(0, port);
    }

    [Theory]
    [InlineData("203.0.113.16:12345")]
    [InlineData("favorite-cat.gl.at.ply.gg:4567")]
    public void Parsed_address_makes_a_valid_invite(string text)
    {
        Assert.True(IpGateRules.TryParseHostPort(text, out var host, out var port, out _));
        var code = InviteCode.Format(new Invite(host, port, "004821"));
        Assert.True(InviteCode.TryParse(code, out var invite, out var error));
        Assert.Null(error);
        Assert.Equal(host, invite!.Address);
        Assert.Equal(port, invite.Port);
    }

    [Fact]
    public void Tailscale_addresses_come_first_and_the_rest_keep_their_order()
    {
        var result = IpGateRules.OrderLocalAddresses(Parse("192.168.1.9", "100.101.102.103", "10.0.0.5", "100.64.0.1"));
        Assert.Equal(new[] { "100.101.102.103", "100.64.0.1", "192.168.1.9", "10.0.0.5" }, result);
    }

    [Fact]
    public void Tailscale_range_boundaries()
    {
        var result = IpGateRules.OrderLocalAddresses(
            Parse("100.63.255.255", "100.128.0.0", "100.64.0.0", "100.127.255.255"));
        Assert.Equal(new[] { "100.64.0.0", "100.127.255.255", "100.63.255.255", "100.128.0.0" }, result);
    }

    [Fact]
    public void Drops_loopback_link_local_unspecified_ipv6_and_duplicates()
    {
        var input = Parse("127.0.0.1", "127.5.5.5", "169.254.10.20", "0.0.0.0", "::1", "fe80::1", "192.168.1.9", "192.168.1.9")
            .Append(null);
        Assert.Equal(new[] { "192.168.1.9" }, IpGateRules.OrderLocalAddresses(input));
    }

    [Fact]
    public void No_addresses_gives_an_empty_list()
    {
        Assert.Empty(IpGateRules.OrderLocalAddresses(Enumerable.Empty<IPAddress?>()));
    }

    // ViaIpGate(gateOpen, tugboatFound, tugboatStopped, lookupOk, transportIndex, tugboatIndex, faulted)

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Fault_counts_as_via_the_gate_exactly_while_it_is_open(bool gateOpen, bool expected)
    {
        // The other facts are what a partial lookup would leave; a fault overrides all of them.
        Assert.Equal(expected, IpGateRules.ViaIpGate(gateOpen, true, false, true, 0, 1, faulted: true));
        Assert.Equal(expected, IpGateRules.ViaIpGate(gateOpen, false, false, false, -1, -1, faulted: true));
        Assert.Equal(expected, IpGateRules.ViaIpGate(gateOpen, true, true, false, -1, 1, faulted: true));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Missing_tugboat_counts_as_via_the_gate_exactly_while_it_is_open(bool gateOpen, bool expected)
    {
        Assert.Equal(expected, IpGateRules.ViaIpGate(gateOpen, false, false, false, -1, -1, faulted: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tugboat_not_listening_means_nobody_came_through_it(bool gateOpen)
    {
        Assert.False(IpGateRules.ViaIpGate(gateOpen, true, true, false, -1, 1, faulted: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unknown_transport_while_tugboat_listens_fails_closed(bool gateOpen)
    {
        // gateOpen false here is the game running Tugboat itself: such a guest still needs the password.
        Assert.True(IpGateRules.ViaIpGate(gateOpen, true, false, false, -1, 1, faulted: false));
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(0, 1, false)]
    [InlineData(2, 1, false)]
    [InlineData(0, 0, true)]
    public void Known_transport_decides_by_index(int transportIndex, int tugboatIndex, bool expected)
    {
        Assert.Equal(expected, IpGateRules.ViaIpGate(true, true, false, true, transportIndex, tugboatIndex, faulted: false));
    }

    // SkipOfflineScene(faulted, eventIndex, eventStopped, runIndex, stopAskedMs, nowMs)
    private const long Asked = 1_000;
    private const long Grace = IpGateRules.StopGraceMs;

    [Theory]
    [InlineData(1_001)]          // the next frame
    [InlineData(2_250)]          // about a second later, as seen in the game
    [InlineData(Asked + Grace)]  // the last moment that still counts
    public void Our_stop_is_skipped_even_when_its_stopped_comes_frames_later(long now)
    {
        Assert.True(IpGateRules.SkipOfflineScene(false, 1, true, 1, Asked, now));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(5_000_000L)]
    public void Our_listener_stopping_by_itself_is_skipped(long now)
    {
        // The gate never asked: the listener failed to bind or its socket died. No clock applies.
        Assert.True(IpGateRules.SkipOfflineScene(false, 1, true, 1, -1, now));
    }

    [Theory]
    [InlineData(0, 1, -1L)]
    [InlineData(0, 1, Asked)]
    [InlineData(2, 1, Asked)]
    [InlineData(1, 0, Asked)]
    public void Another_transports_stop_runs_as_the_game_would(int eventIndex, int runIndex, long stopAsked)
    {
        // The platform (or offline) server stopping, the host quitting, alongside an open or closing gate.
        Assert.False(IpGateRules.SkipOfflineScene(false, eventIndex, true, runIndex, stopAsked, 1_500));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(-1)]
    public void Without_a_gate_run_nothing_is_skipped(int eventIndex)
    {
        // A Tugboat server the game runs itself, or none at all: the gate never touched it.
        Assert.False(IpGateRules.SkipOfflineScene(false, eventIndex, true, -1, -1, 1_500));
        Assert.False(IpGateRules.SkipOfflineScene(false, eventIndex, true, -1, Asked, 1_500));
    }

    [Theory]
    [InlineData(1, true, 1, Asked)]
    [InlineData(1, true, 1, -1L)]
    [InlineData(0, true, 0, Asked)]
    public void A_fault_runs_as_the_game_would(int eventIndex, bool stopped, int runIndex, long stopAsked)
    {
        Assert.False(IpGateRules.SkipOfflineScene(true, eventIndex, stopped, runIndex, stopAsked, 1_500));
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(-1, -1)]
    [InlineData(-5, -5)]
    public void An_unknown_index_runs_as_the_game_would(int eventIndex, int runIndex)
    {
        Assert.False(IpGateRules.SkipOfflineScene(false, eventIndex, true, runIndex, Asked, 1_500));
    }

    [Fact]
    public void States_other_than_stopped_run_as_the_game_would()
    {
        // Starting, Started and Stopping of the gate's own run: the opening path is left as it is.
        Assert.False(IpGateRules.SkipOfflineScene(false, 1, false, 1, -1, 1_500));
        Assert.False(IpGateRules.SkipOfflineScene(false, 1, false, 1, Asked, 1_500));
    }

    [Theory]
    [InlineData(Asked + Grace + 1)]
    [InlineData(Asked + 10 * Grace)]
    public void A_stop_that_never_came_in_time_is_left_to_the_game(long now)
    {
        Assert.False(IpGateRules.SkipOfflineScene(false, 1, true, 1, Asked, now));
    }

    // GateRunOver(faulted, tugboatFound, tugboatStopped, stopAskedMs, nowMs)

    [Theory]
    [InlineData(true, true, false, -1L, 1_500L)]   // state could not be read
    [InlineData(false, false, false, -1L, 1_500L)] // no Tugboat at the run's index
    [InlineData(false, true, true, -1L, 1_500L)]   // reads Stopped: its Stopped was already reported
    [InlineData(false, true, true, Asked, 1_500L)]
    [InlineData(false, true, false, Asked, Asked + Grace + 1)] // asked long ago and still not stopped
    public void The_gate_run_is_dropped_when_it_is_over_or_cannot_be_followed(bool faulted, bool found, bool stopped,
        long stopAsked, long now)
    {
        Assert.True(IpGateRules.GateRunOver(faulted, found, stopped, stopAsked, now));
    }

    [Theory]
    [InlineData(-1L, 1_500L)]
    [InlineData(-1L, 5_000_000L)]       // listening for hours: still the gate's
    [InlineData(Asked, Asked + 1)]      // stopping, within the grace
    [InlineData(Asked, Asked + Grace)]
    public void The_gate_run_is_kept_while_its_listener_runs_or_is_stopping(long stopAsked, long now)
    {
        Assert.False(IpGateRules.GateRunOver(false, true, false, stopAsked, now));
    }

    // AfterHostHashReset(faulted, eventIndex, eventStarted, runIndex, otherServerStarted)

    [Fact]
    public void Our_runs_change_while_the_world_runs_reseeds()
    {
        // Starting at open, Stopping and Stopped at close, a self-stop or a failed open: all but Started.
        Assert.Equal(IpGateRules.HostHashStep.Reseed, IpGateRules.AfterHostHashReset(false, 1, false, 1, true));
        Assert.Equal(IpGateRules.HostHashStep.Reseed, IpGateRules.AfterHostHashReset(false, 0, false, 0, true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_whole_server_stop_is_left_to_the_game(bool faulted)
    {
        // No other server reads Started: the host is leaving, the hash stays empty as it would without the gate.
        var expected = faulted ? IpGateRules.HostHashStep.Unsafe : IpGateRules.HostHashStep.Leave;
        Assert.Equal(expected, IpGateRules.AfterHostHashReset(faulted, 1, false, 1, false));
    }

    [Theory]
    [InlineData(0, false, true)]
    [InlineData(2, false, true)]
    [InlineData(0, true, false)]
    [InlineData(0, false, false)]
    public void Another_transports_change_is_left_to_the_game(int eventIndex, bool faulted, bool otherStarted)
    {
        Assert.Equal(IpGateRules.HostHashStep.Leave,
            IpGateRules.AfterHostHashReset(faulted, eventIndex, false, 1, otherStarted));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(-1, true)]
    public void Without_a_gate_run_the_hash_is_left_to_the_game(int eventIndex, bool faulted)
    {
        // A Tugboat server the game runs itself, or the platform server: the gate never touched it.
        Assert.Equal(IpGateRules.HostHashStep.Leave, IpGateRules.AfterHostHashReset(faulted, eventIndex, false, -1, true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Our_runs_started_is_left_to_the_game_which_seeds_it(bool faulted)
    {
        Assert.Equal(IpGateRules.HostHashStep.Leave, IpGateRules.AfterHostHashReset(faulted, 1, true, 1, true));
    }

    [Fact]
    public void A_fault_on_our_runs_change_makes_the_gate_unsafe()
    {
        Assert.Equal(IpGateRules.HostHashStep.Unsafe, IpGateRules.AfterHostHashReset(true, 1, false, 1, true));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-7)]
    public void An_unknown_index_while_the_gate_has_a_run_makes_it_unsafe(int eventIndex)
    {
        Assert.Equal(IpGateRules.HostHashStep.Unsafe, IpGateRules.AfterHostHashReset(false, eventIndex, false, 1, true));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWX", false)]   // 24
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ", false)] // 26
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXY", true)]   // 25
    public void A_reseed_counts_only_with_the_games_length(string? hash, bool expected)
    {
        Assert.Equal(expected, IpGateRules.HostHashSeeded(hash));
    }

    private static IPAddress?[] Parse(params string[] texts) => texts.Select(t => (IPAddress?)IPAddress.Parse(t)).ToArray();
}
