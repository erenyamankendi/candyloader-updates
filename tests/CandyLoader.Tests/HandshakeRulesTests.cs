using System.Collections.Generic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class HandshakeRulesTests
{
    private static HelloBody Hello(int protocol = 1, string game = "0.4.8f8", string platform = "Xbox",
        Dictionary<string, int>? modules = null, string? password = "483921") => new()
    {
        Protocol = protocol,
        ModVersion = "1.0.0",
        GameVersion = game,
        Platform = platform,
        PlayerCode = "p1",
        PlayerName = "Guest",
        Modules = modules ?? new Dictionary<string, int> { ["slot"] = 1 },
        InvitePassword = password,
    };

    private static ServerFacts Server(int protocol = 1, string game = "0.4.8f8",
        Dictionary<string, int>? modules = null, string? password = "483921", int playerLimit = 0) => new(
        protocol, game,
        modules ?? new Dictionary<string, int> { ["slot"] = 1 },
        new Dictionary<string, string> { ["slot"] = "Slot" },
        password, playerLimit);

    [Fact] public void Matching_hello_is_accepted() => Assert.Null(HandshakeRules.RejectReason(Hello(), Server(), false));

    [Fact] public void Protocol_mismatch_is_rejected_first()
    {
        Assert.Equal("CandyNet sürümü uyuşmuyor: sen 2, sunucu 1. Modhane'den güncelle.",
            HandshakeRules.RejectReason(Hello(protocol: 2, game: "other"), Server(), false));
    }

    [Fact] public void Game_version_mismatch_from_steam_names_the_beta_setting() =>
        Assert.Equal("Sürüm uyuşmuyor: sen 0.4.7f12, sunucu 0.4.8f8. İki taraf aynı oyun sürümünde olmalı. (Steam'de: Özellikler → Betalar)",
            HandshakeRules.RejectReason(Hello(game: "0.4.7f12", platform: "Steam"), Server(), false));

    [Theory]
    [InlineData("0.4.8f10", "0.4.8f8", true)]
    [InlineData("0.4.8f8", "0.4.8f10", true)]
    [InlineData("0.4.8f8", "0.4.8f8", true)]
    [InlineData("weird", "weird", true)]
    [InlineData("0.4.7f12", "0.4.8f8", false)]
    [InlineData("0.4.80f1", "0.4.8f1", false)]
    [InlineData("0.4.8", "0.4.8f8", false)]
    [InlineData("0.4.8f", "0.4.8f8", false)]
    [InlineData("0.4.8fx", "0.4.8f8", false)]
    [InlineData("0.4.8-beta f1", "0.4.8f8", false)]
    [InlineData("f8", "f10", false)]
    [InlineData("", "0.4.8f8", false)]
    [InlineData(null, "0.4.8f8", false)]
    [InlineData(null, null, true)]
    public void Game_versions_match_up_to_the_build_number(string? guest, string? server, bool same) =>
        Assert.Equal(same, HandshakeRules.SameGameVersion(guest, server));

    [Fact] public void Hotfix_build_difference_is_accepted() =>
        Assert.Null(HandshakeRules.RejectReason(Hello(game: "0.4.8f10", platform: "Steam"), Server(), false));

    [Fact] public void Game_version_mismatch_from_xbox_has_no_steam_hint() =>
        Assert.Equal("Sürüm uyuşmuyor: sen 0.4.7f12, sunucu 0.4.8f8. İki taraf aynı oyun sürümünde olmalı.",
            HandshakeRules.RejectReason(Hello(game: "0.4.7f12"), Server(), false));

    [Fact] public void Older_module_is_rejected_with_versions() =>
        Assert.Equal("Sunucu Slot v2 istiyor, sende v1. Modhane'den güncelle.",
            HandshakeRules.RejectReason(Hello(modules: new() { ["slot"] = 1 }), Server(modules: new() { ["slot"] = 2 }), false));

    [Fact] public void Missing_and_extra_modules_are_rejected()
    {
        Assert.Equal("Sunucu Slot modülünü istiyor, sende yok. Modhane'den güncelle.",
            HandshakeRules.RejectReason(Hello(modules: new()), Server(modules: new() { ["slot"] = 1 }), false));
        Assert.Equal("Sende sunucuda olmayan plinko modülü var. Sunucuyla aynı CandyLoader sürümünü kur.",
            HandshakeRules.RejectReason(Hello(modules: new() { ["slot"] = 1, ["plinko"] = 1 }), Server(modules: new() { ["slot"] = 1 }), false));
    }

    [Fact] public void Several_wrong_modules_report_server_modules_first_in_ordinal_order()
    {
        var server = new ServerFacts(1, "0.4.8f8",
            new Dictionary<string, int> { ["b"] = 1, ["a"] = 1 },
            new Dictionary<string, string> { ["a"] = "A", ["b"] = "B" }, null);
        Assert.Equal("Sunucu A modülünü istiyor, sende yok. Modhane'den güncelle.",
            HandshakeRules.RejectReason(Hello(modules: new() { ["z"] = 1, ["y"] = 1 }), server, false));
        var server2 = new ServerFacts(1, "0.4.8f8", new Dictionary<string, int>(), new Dictionary<string, string>(), null);
        Assert.Equal("Sende sunucuda olmayan y modülü var. Sunucuyla aynı CandyLoader sürümünü kur.",
            HandshakeRules.RejectReason(Hello(modules: new() { ["z"] = 1, ["y"] = 1 }), server2, false));
    }

    [Fact] public void Module_without_display_name_falls_back_to_id()
    {
        var server = new ServerFacts(1, "0.4.8f8", new Dictionary<string, int> { ["slot"] = 1 },
            new Dictionary<string, string>(), null);
        Assert.Equal("Sunucu slot modülünü istiyor, sende yok. Modhane'den güncelle.",
            HandshakeRules.RejectReason(Hello(modules: new()), server, false));
    }

    [Fact] public void Password_is_checked_only_through_ip_gate()
    {
        Assert.Null(HandshakeRules.RejectReason(Hello(password: null), Server(), viaIpGate: false));
        Assert.Equal("Davet şifresi yanlış ya da süresi geçmiş.", HandshakeRules.RejectReason(Hello(password: "000000"), Server(), true));
        Assert.Equal("Davet şifresi yanlış ya da süresi geçmiş.", HandshakeRules.RejectReason(Hello(), Server(password: null), true)); // gate password missing = closed
        Assert.Null(HandshakeRules.RejectReason(Hello(), Server(), true));
        Assert.Equal(HandshakeRules.WrongPassword, HandshakeRules.RejectReason(Hello(password: "000000"), Server(), true));
    }

    [Theory]
    [InlineData(0, 4, false)]
    [InlineData(2, 4, false)]
    [InlineData(3, 4, true)]     // the host plus three guests: no room for another
    [InlineData(5, 4, true)]
    [InlineData(0, 1, true)]     // a limit of one is the host alone
    [InlineData(10, 0, false)]   // limit unknown: never full
    public void Server_is_full_when_other_remote_clients_reach_the_limit_less_the_host(int others, int limit, bool full) =>
        Assert.Equal(full, HandshakeRules.ServerFull(others, limit));

    [Fact] public void Full_server_turns_away_only_ip_guests_and_after_the_password()
    {
        var full = Server(playerLimit: 4);
        Assert.Equal("Sunucu dolu.", HandshakeRules.RejectReason(Hello(), full, true, otherRemoteClients: 3));
        Assert.Null(HandshakeRules.RejectReason(Hello(), full, true, otherRemoteClients: 2));
        Assert.Null(HandshakeRules.RejectReason(Hello(), full, false, otherRemoteClients: 3));   // platform gate: the game's limit
        Assert.Equal("Davet şifresi yanlış ya da süresi geçmiş.",
            HandshakeRules.RejectReason(Hello(password: "000000"), full, true, otherRemoteClients: 3));
        Assert.Null(HandshakeRules.RejectReason(Hello(), Server(), true, otherRemoteClients: 50));  // limit unknown
    }

    [Fact] public void Hello_with_null_fields_from_an_untrusted_peer_does_not_throw()
    {
        var h = Hello();
        h.Modules = null!;
        h.GameVersion = null!;
        var reason = HandshakeRules.RejectReason(h, Server(), false);
        Assert.StartsWith("Sürüm uyuşmuyor:", reason);

        h.GameVersion = "0.4.8f8";
        Assert.Equal("Sunucu Slot modülünü istiyor, sende yok. Modhane'den güncelle.", HandshakeRules.RejectReason(h, Server(), false));
        Assert.Null(HandshakeRules.RejectReason(h, Server(modules: new()), false));
    }

    [Fact] public void Json_round_trips_bodies_and_rejects_garbage()
    {
        Assert.True(Json.TryRead<HelloBody>(Json.Write(Hello()), out var h)); Assert.Equal("0.4.8f8", h!.GameVersion);
        Assert.False(Json.TryRead<HelloBody>("{not json", out _));
        Assert.False(Json.TryRead<HelloBody>("null", out _));
        Assert.False(Json.TryRead<HelloBody>("", out _));
        Assert.Contains("\"yonetici\"", Json.Write(new WelcomeBody { RoleId = "yonetici" }));
    }

    [Fact] public void Welcome_round_trips_with_snapshot_and_role()
    {
        var w = new WelcomeBody { RoleId = "oyuncu", RoleName = "Oyuncu", Features = { "plinko.play" }, MemberKey = "k", WorldId = "w", Snapshot = new() { new StateEntry("slot.bets", 3, "{}") } };
        Assert.True(Json.TryRead<WelcomeBody>(Json.Write(w), out var r));
        Assert.Equal("oyuncu", r!.RoleId);
        Assert.Equal("Oyuncu", r.RoleName);
        Assert.Equal("plinko.play", Assert.Single(r.Features));
        Assert.Equal(new StateEntry("slot.bets", 3, "{}"), Assert.Single(r.Snapshot));
    }
}
