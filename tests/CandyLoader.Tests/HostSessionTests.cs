using System.Collections.Generic;
using System.Linq;
using CandyLoader.Access.Application;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class HostSessionTests
{
    private const string Bets = "slot.bets";

    // ---- fixture ----

    private static EventBody Ev(string name, string data) => new() { Module = "test", Name = name, Data = data };

    /// <summary>
    /// Module slot v1 with slot.bets (Manager, "bad" is invalid, "boom" makes the validator throw)
    /// and module test with actions ("crash" throws).
    /// </summary>
    private static ModuleSet Modules() => new(new[]
    {
        new ModuleSpec
        {
            Id = "slot", DisplayName = "Slot", Version = 1,
            Keys =
            {
                new StateKeySpec
                {
                    Key = Bets, DefaultValue = "default", EditFeature = SlotNet.FeatureEditBets,
                    Validate = v => v == "boom" ? throw new System.InvalidOperationException("kaboom")
                        : v == "bad" ? "Geçersiz." : null,
                },
            },
        },
        new ModuleSpec
        {
            Id = "test", DisplayName = "Test", Version = 1,
            Actions =
            {
                // The event data records the role the action ran with.
                new ActionSpec { Name = "echo", Feature = PlinkoNet.FeaturePlay,
                    Handle = c => new ActionOutcome { Broadcast = { Ev("echo", c.RoleId + ":" + c.Data) } } },
                new ActionSpec { Name = "whisper", Feature = PlinkoNet.FeaturePlay,
                    Handle = c => new ActionOutcome { ToSender = { Ev("whisper", c.Data) } } },
                new ActionSpec { Name = "set", Feature = PlinkoNet.FeaturePlay,
                    Handle = c => new ActionOutcome { StateChanges = { (Bets, c.Data) } } },
                new ActionSpec { Name = "boss",
                    Handle = c => new ActionOutcome { Broadcast = { Ev("boss", c.Data) } } },
                new ActionSpec { Name = "fail", Feature = PlinkoNet.FeaturePlay,
                    Handle = _ => new ActionOutcome { Error = "Olmaz.", Broadcast = { Ev("fail", "") }, StateChanges = { (Bets, "nope") } } },
                new ActionSpec { Name = "crash", Feature = PlinkoNet.FeaturePlay,
                    Handle = _ => throw new System.InvalidOperationException("kaboom") },
                // Module bookkeeping by member key: the runtime writes the missing key into the exception message.
                new ActionSpec { Name = "lookup", Feature = PlinkoNet.FeaturePlay,
                    Handle = c => new ActionOutcome { ToSender = { Ev("lookup", new Dictionary<string, int>()[c.MemberKey].ToString()) } } },
                // A module whose message names some other member's key.
                new ActionSpec { Name = "leak", Feature = PlinkoNet.FeaturePlay,
                    Handle = c => throw new KeyNotFoundException("no balance for " + c.Data) },
                // A buggy module: the data picks which malformed outcome comes back.
                new ActionSpec { Name = "shape", Feature = PlinkoNet.FeaturePlay, Handle = c => Shape(c.Data) },
            },
        },
    });

    /// <summary>Malformed outcomes. Each also carries a good change of slot.bets to "x1" that must not be applied.</summary>
    private static ActionOutcome Shape(string kind) => kind switch
    {
        "null" => null!,
        "nobroadcast" => new ActionOutcome { Broadcast = null!, StateChanges = { (Bets, "x1") } },
        "nosender" => new ActionOutcome { ToSender = null!, StateChanges = { (Bets, "x1") } },
        "nochanges" => new ActionOutcome { StateChanges = null!, Broadcast = { Ev("shape", "") } },
        "nullevent" => new ActionOutcome { Broadcast = { Ev("shape", ""), null! }, StateChanges = { (Bets, "x1") } },
        "nullwhisper" => new ActionOutcome { ToSender = { null! }, StateChanges = { (Bets, "x1") } },
        "nodata" => new ActionOutcome { ToSender = { new EventBody { Module = "test", Name = "shape", Data = null! } }, StateChanges = { (Bets, "x1") } },
        "unknownkey" => new ActionOutcome { StateChanges = { (Bets, "x1"), ("slot.nope", "1") }, Broadcast = { Ev("shape", "") } },
        "nullkey" => new ActionOutcome { StateChanges = { (Bets, "x1"), (null!, "1") } },
        "nullvalue" => new ActionOutcome { StateChanges = { (Bets, "x1"), (Bets, null!) } },
        "invalid" => new ActionOutcome { StateChanges = { (Bets, "x1"), (Bets, "bad") }, Broadcast = { Ev("shape", "") } },
        "throws" => new ActionOutcome { StateChanges = { (Bets, "x1"), (Bets, "boom") }, Broadcast = { Ev("shape", "") } },
        _ => new ActionOutcome { StateChanges = { (Bets, "x1"), (Bets, "x2") }, Broadcast = { Ev("shape", kind) } },
    };

    private static ServerFacts Facts(ModuleSet m, string? password, int playerLimit = 0) =>
        new(Protocol.Version, "0.4.8f8", m.Versions(), m.Names(), password, playerLimit);

    /// <summary>A seeded world "w1" whose member keys are k1, k2, ...</summary>
    internal sealed class Rig
    {
        public readonly WorldState State = new();
        public readonly AccessService Members;
        public readonly HostSession Host;
        private int _keys;

        public Rig(string? password = null, int playerLimit = 0)
        {
            var modules = Modules();
            modules.SeedDefaults(State);
            Members = TestAccess.New("w1", () => "k" + ++_keys);
            Host = new HostSession(modules, State, Members, Facts(modules, password, playerLimit), TestAccess.Room());
        }
    }

    private static HostSession Host() => new Rig().Host;

    private static HelloBody Hello(string name, string? key = null, string game = "0.4.8f8", string? password = null) => new()
    {
        Protocol = Protocol.Version,
        ModVersion = "1.0.0",
        GameVersion = game,
        Platform = "Steam",
        PlayerCode = "pc-" + name,
        PlayerName = name,
        Modules = new Dictionary<string, int> { ["slot"] = 1, ["test"] = 1 },
        MemberKey = key,
        InvitePassword = password,
    };

    private static NetMessage In<T>(MsgType type, T body) => new(Dir.ToServer, type, 1, Json.Write(body));
    private static NetMessage Raw(MsgType type, string body) => new(Dir.ToServer, type, 1, body);
    private static NetMessage Req(long id, string key, string value) =>
        In(MsgType.Request, new RequestBody { ReqId = id, Key = key, Value = value });
    private static NetMessage Act(long id, string module, string name, string data) =>
        In(MsgType.Action, new ActionBody { ActId = id, Module = module, Name = name, Data = data });

    /// <summary>Connects, spawns and accepts a guest; returns the commands of its Hello.</summary>
    private static IReadOnlyList<HostCommand> Join(HostSession h, int conn, string name, string? key = null)
    {
        h.OnConnected(conn, 0);
        h.OnPlayerSpawned(conn, name, 0);
        return h.OnMessage(conn, In(MsgType.Hello, Hello(name, key)), false, 1);
    }

    /// <summary>A guest that spawned and got Hi but has not answered.</summary>
    private static void Pending(HostSession h, int conn, string name)
    {
        h.OnConnected(conn, 0);
        h.OnPlayerSpawned(conn, name, 0);
    }

    private static List<SendTo> Sent(IEnumerable<HostCommand> cmds, MsgType type) =>
        cmds.OfType<SendTo>().Where(s => s.Msg.Type == type).ToList();

    private static T Read<T>(NetMessage m)
    {
        Assert.True(Json.TryRead<T>(m.Body, out var value), "body did not parse: " + m.Body);
        return value!;
    }

    /// <summary>The single command must be a failed Result to conn; returns its error.</summary>
    private static string? Error(IReadOnlyList<HostCommand> cmds, int conn)
    {
        var s = Assert.IsType<SendTo>(Assert.Single(cmds));
        Assert.Equal(conn, s.ConnId);
        Assert.Equal(MsgType.Result, s.Msg.Type);
        var r = Read<ResultBody>(s.Msg);
        Assert.False(r.Ok);
        return r.Error;
    }

    private static void AssertOk(IEnumerable<HostCommand> cmds, int conn, long id)
    {
        var s = Assert.Single(Sent(cmds, MsgType.Result));
        Assert.Equal(conn, s.ConnId);
        var r = Read<ResultBody>(s.Msg);
        Assert.True(r.Ok);
        Assert.Equal(id, r.ReqId);
        Assert.Null(r.Error);
    }

    private static void AssertEvent(string name, string data, EventBody e)
    {
        Assert.Equal("test", e.Module);
        Assert.Equal(name, e.Name);
        Assert.Equal(data, e.Data);
    }

    // ---- timeouts ----

    [Fact] public void Slow_loading_guest_is_not_kicked_before_spawn()
    {
        var h = Host(); h.OnConnected(1, 0);
        Assert.Empty(h.Tick(60).OfType<Kick>());               // 60 s loading, no spawn yet
        h.OnPlayerSpawned(1, "Ece", 60);
        Assert.Empty(h.Tick(69).OfType<Kick>());
        var cmds = h.Tick(70.1);
        Assert.Equal(1, Assert.Single(cmds.OfType<Kick>()).ConnId);
        Assert.Equal(new LogLine("Ece modsuz olduğu için çıkarıldı."), Assert.Single(cmds.OfType<LogLine>()));

        // A kicked connection gets no second Kick and a late Hello is not accepted.
        Assert.Empty(h.OnMessage(1, In(MsgType.Hello, Hello("Ece")), false, 71));
        Assert.Empty(h.Tick(500));
    }

    [Fact] public void Never_spawning_connection_is_kicked_after_120_seconds()
    {
        var h = Host(); h.OnConnected(1, 0);
        Assert.Empty(h.Tick(119));
        var cmds = h.Tick(120.1);
        Assert.Equal(2, cmds.Count);
        Assert.Equal(1, Assert.Single(cmds.OfType<Kick>()).ConnId);
        Assert.Equal(new LogLine("1 numaralı bağlantı 120 saniyede oyuna girmedi, çıkarıldı."), Assert.Single(cmds.OfType<LogLine>()));
        Assert.Empty(h.Tick(300));
    }

    [Fact] public void Spawn_sends_Hi_with_world_id()
    {
        var h = Host(); h.OnConnected(1, 0);
        var s = Assert.IsType<SendTo>(Assert.Single(h.OnPlayerSpawned(1, "Ece", 3)));
        Assert.Equal(1, s.ConnId);
        Assert.Equal(Dir.ToClient, s.Msg.Dir);
        Assert.Equal(MsgType.Hi, s.Msg.Type);
        var hi = Read<HiBody>(s.Msg);
        Assert.Equal("w1", hi.WorldId);
        Assert.Equal(Protocol.Version, hi.Protocol);
    }

    // ---- hello ----

    [Fact] public void Accepted_hello_gets_welcome_with_only_own_key_and_snapshot()
    {
        var r = new Rig(); var h = r.Host;
        var first = Join(h, 1, "Ahmet");
        Assert.Equal("k1", Read<WelcomeBody>(Assert.Single(Sent(first, MsgType.Welcome)).Msg).MemberKey);

        var second = Join(h, 2, "Ece");
        var w = Assert.Single(Sent(second, MsgType.Welcome));
        Assert.Equal(2, w.ConnId);
        Assert.Contains("k2", w.Msg.Body);
        Assert.DoesNotContain("k1", w.Msg.Body);
        var body = Read<WelcomeBody>(w.Msg);
        Assert.Equal("k2", body.MemberKey);
        Assert.Equal("w1", body.WorldId);
        Assert.Equal(TestAccess.Player, body.RoleId);
        Assert.Equal(new[] { new StateEntry(Bets, 1, "default") }, body.Snapshot);

        // Exactly: the Welcome, the join log line (no key in it), and a members save.
        Assert.Equal(new HostCommand[] { w, new LogLine("Ece katıldı (Steam, CandyLoader 1.0.0)"), new UsersChanged() }, second);
        Assert.Equal(2, r.Members.Users.Count);
    }

    [Fact] public void Rejected_hello_gets_reason_then_kick_after_two_seconds()
    {
        var r = new Rig(); var h = r.Host; Pending(h, 1, "Ece");
        var reason = "Sürüm uyuşmuyor: sen 0.4.7f12, sunucu 0.4.8f8. İki taraf aynı oyun sürümünde olmalı. (Steam'de: Özellikler → Betalar)";
        var cmds = h.OnMessage(1, In(MsgType.Hello, Hello("Ece", game: "0.4.7f12")), false, 5);
        var s = Assert.Single(Sent(cmds, MsgType.Reject));
        Assert.Equal(1, s.ConnId);
        Assert.Equal(reason, Read<RejectBody>(s.Msg).Reason);
        Assert.Equal(new HostCommand[] { s, new LogLine("Ece reddedildi: " + reason) }, cmds);
        Assert.Empty(r.Members.Users);
        Assert.Equal(new GuestInfo(1, "Ece", "Steam", "1.0.0", "Oyuncu", 0, false, 1), Assert.Single(h.Guests));

        Assert.Empty(h.OnMessage(1, In(MsgType.Hello, Hello("Ece")), false, 6)); // no second chance before the kick
        Assert.Empty(h.Tick(6.9));
        Assert.Equal(new HostCommand[] { new Kick(1, reason) }, h.Tick(7.1));
        Assert.Empty(h.Tick(20));                                                // no modsuz kick on top
    }

    [Fact] public void Rejected_hello_before_spawn_is_logged_with_the_connection_id()
    {
        var h = Host(); h.OnConnected(2, 0);
        var cmds = h.OnMessage(2, In(MsgType.Hello, Hello("Ece", game: "0.4.7f12")), false, 1);
        Assert.Single(Sent(cmds, MsgType.Reject));
        Assert.Equal(new LogLine("2 numaralı bağlantı reddedildi: Sürüm uyuşmuyor: sen 0.4.7f12, sunucu 0.4.8f8. İki taraf aynı oyun sürümünde olmalı. (Steam'de: Özellikler → Betalar)"),
            Assert.Single(cmds.OfType<LogLine>()));
        Assert.Equal(2, Assert.Single(h.Tick(3.1).OfType<Kick>()).ConnId);
    }

    [Fact] public void Hello_before_spawn_is_accepted()
    {
        var h = Host(); h.OnConnected(1, 0);
        var cmds = h.OnMessage(1, In(MsgType.Hello, Hello("Ahmet")), false, 1);
        Assert.Single(Sent(cmds, MsgType.Welcome));
        Assert.Contains(new LogLine("Ahmet katıldı (Steam, CandyLoader 1.0.0)"), cmds);
        Assert.Empty(h.OnPlayerSpawned(1, "Ahmet", 2));   // already accepted: no Hi
        Assert.Empty(h.Tick(500));                         // and no timeout
    }

    [Fact] public void Known_manager_key_keeps_role_after_reconnect_and_unknown_key_gets_fresh_player_key()
    {
        var r = new Rig(); var h = r.Host;
        Join(h, 1, "Ahmet"); h.SetRole(1, TestAccess.Manager); h.OnDisconnected(1);

        var back = Read<WelcomeBody>(Assert.Single(Sent(Join(h, 5, "Ahmet", key: "k1"), MsgType.Welcome)).Msg);
        Assert.Equal(TestAccess.Manager, back.RoleId);
        Assert.Equal("k1", back.MemberKey);

        var forged = Read<WelcomeBody>(Assert.Single(Sent(Join(h, 6, "Eve", key: "from-another-host"), MsgType.Welcome)).Msg);
        Assert.Equal(TestAccess.Player, forged.RoleId);
        Assert.Equal("k2", forged.MemberKey);
    }

    [Fact] public void Ip_gate_hello_needs_the_current_invite_password()
    {
        var h = new Rig(password: "483921").Host;
        Pending(h, 1, "Ahmet");
        var wrong = h.OnMessage(1, In(MsgType.Hello, Hello("Ahmet", password: "000000")), true, 1);
        Assert.Equal("Davet şifresi yanlış ya da süresi geçmiş.", Read<RejectBody>(Assert.Single(Sent(wrong, MsgType.Reject)).Msg).Reason);
        var rejectLog = Assert.Single(wrong.OfType<LogLine>()).Text;
        Assert.Equal("Ahmet reddedildi: Davet şifresi yanlış ya da süresi geçmiş.", rejectLog);
        Assert.DoesNotContain("483921", rejectLog);
        Assert.DoesNotContain("000000", rejectLog);

        Pending(h, 2, "Ece");   // the platform gate does not ask for the password
        Assert.Single(Sent(h.OnMessage(2, In(MsgType.Hello, Hello("Ece")), false, 1), MsgType.Welcome));

        h.UpdateFacts(Facts(Modules(), "111111"));
        Pending(h, 3, "Can");
        Assert.Single(Sent(h.OnMessage(3, In(MsgType.Hello, Hello("Can", password: "483921")), true, 1), MsgType.Reject));
        Pending(h, 4, "Deniz");
        var ok = h.OnMessage(4, In(MsgType.Hello, Hello("Deniz", password: "111111")), true, 1);
        Assert.Single(Sent(ok, MsgType.Welcome));
        Assert.All(ok.OfType<LogLine>(), l => Assert.DoesNotContain("111111", l.Text));
    }

    // ---- ignored input ----

    [Fact] public void Non_hello_from_unaccepted_guest_and_wrong_direction_are_ignored()
    {
        var r = new Rig(); var h = r.Host; Pending(h, 1, "Ahmet");
        Assert.Empty(h.OnMessage(1, Req(1, Bets, "v2"), false, 1));              // Request before Welcome
        Assert.Empty(h.OnMessage(1, Act(2, "test", "echo", "x"), false, 1));
        Assert.Empty(h.OnMessage(1, In(MsgType.Ping, new PingBody { RttMs = 5 }), false, 1));
        Assert.Empty(h.OnMessage(1, new NetMessage(Dir.ToClient, MsgType.State, 1, Json.Write(new StateEntry(Bets, 9, "x"))), false, 1));
        Assert.Empty(h.OnMessage(1, new NetMessage(Dir.ToClient, MsgType.Hello, 1, Json.Write(Hello("Ahmet"))), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Hello, "{"), false, 1));         // bad JSON
        Assert.Empty(h.OnMessage(99, In(MsgType.Hello, Hello("Eve")), false, 1)); // unknown connection
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));
        Assert.Empty(r.Members.Users);
        var g = Assert.Single(h.Guests);
        Assert.False(g.Accepted);
        Assert.Equal(0, g.RttMs);

        // Still pending: a proper Hello is accepted, and a second Hello is ignored.
        Assert.Single(Sent(h.OnMessage(1, In(MsgType.Hello, Hello("Ahmet")), false, 2), MsgType.Welcome));
        Assert.Empty(h.OnMessage(1, In(MsgType.Hello, Hello("Ahmet")), false, 3));

        // Host-to-guest types are ignored even from an accepted guest.
        Assert.Empty(h.OnMessage(1, In(MsgType.Hi, new HiBody { Protocol = 1, WorldId = "w1" }), false, 3));
        Assert.Empty(h.OnMessage(1, In(MsgType.Welcome, new WelcomeBody { RoleId = TestAccess.Admin }), false, 3));
        Assert.Empty(h.OnMessage(1, In(MsgType.Reject, new RejectBody { Reason = "x" }), false, 3));
        Assert.Empty(h.OnMessage(1, In(MsgType.State, new StateEntry(Bets, 9, "x")), false, 3));
        Assert.Empty(h.OnMessage(1, In(MsgType.Result, new ResultBody { Ok = true }), false, 3));
        Assert.Empty(h.OnMessage(1, In(MsgType.Event, Ev("echo", "x")), false, 3));
        Assert.Empty(h.OnMessage(1, new NetMessage(Dir.ToClient, MsgType.Request, 1, Json.Write(new RequestBody { ReqId = 1, Key = Bets, Value = "v2" })), false, 3));
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));
    }

    [Fact] public void Explicit_json_nulls_and_garbage_in_bodies_are_ignored_without_exception()
    {
        var r = new Rig(); var h = r.Host;
        Join(h, 1, "Ahmet"); h.SetRole(1, TestAccess.Manager);
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Request, "{\"ReqId\":5,\"Key\":null,\"Value\":null}"), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Request, "{\"ReqId\":6,\"Key\":\"slot.bets\",\"Value\":null}"), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Request, "{\"ReqId\":null,\"Key\":\"slot.bets\",\"Value\":\"v2\"}"), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Request, ""), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Request, "null"), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Action, "{\"ActId\":7,\"Module\":null,\"Name\":null,\"Data\":null}"), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Action, "{\"ActId\":8,\"Module\":\"test\",\"Name\":\"echo\",\"Data\":null}"), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Action, "[1,2]"), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Ping, "{\"RttMs\":null}"), false, 1));
        Assert.Empty(h.OnMessage(1, Raw(MsgType.Ping, "xyz"), false, 1));
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));

        // A Hello with null modules is rejected with a reason, not an exception.
        Pending(h, 2, "Ece");
        var rejected = h.OnMessage(2, Raw(MsgType.Hello, "{\"Protocol\":2,\"GameVersion\":\"0.4.8f8\",\"Modules\":null,\"PlayerName\":null}"), false, 1);
        Assert.Equal("Sunucu Slot modülünü istiyor, sende yok. Modhane'den güncelle.",
            Read<RejectBody>(Assert.Single(Sent(rejected, MsgType.Reject)).Msg).Reason);

        // A matching Hello with null strings is accepted with empty texts.
        Pending(h, 3, "Can");
        var accepted = h.OnMessage(3, Raw(MsgType.Hello,
            "{\"Protocol\":2,\"GameVersion\":\"0.4.8f8\",\"Modules\":{\"slot\":1,\"test\":1},\"Platform\":null,\"ModVersion\":null," +
            "\"PlayerName\":null,\"PlayerCode\":null,\"MemberKey\":null,\"InvitePassword\":null}"), false, 1);
        Assert.Single(Sent(accepted, MsgType.Welcome));
        Assert.Contains(new LogLine("Can katıldı (, CandyLoader )"), accepted);
        Assert.Equal(new GuestInfo(3, "Can", "", "", "Oyuncu", 0, true, 3), h.Guests.Single(g => g.ConnId == 3));
    }

    [Fact] public void Unknown_connections_and_repeated_spawns_or_connects_are_ignored()
    {
        var h = Host();
        Assert.Empty(h.OnPlayerSpawned(7, "Ghost", 0));
        Assert.Empty(h.OnDisconnected(7));
        Assert.Empty(h.SetRole(7, TestAccess.Manager));
        Assert.Empty(h.Guests);

        h.OnConnected(1, 0);
        Assert.Single(h.OnPlayerSpawned(1, "Ece", 0));        // Hi
        Assert.Empty(h.OnPlayerSpawned(1, "Ece", 5));         // no second Hi, clock not restarted
        h.OnConnected(2, 0);
        Assert.Empty(h.OnConnected(2, 50));                   // clock not restarted either
        var kicks = h.Tick(10.1).OfType<Kick>().ToList();
        Assert.Equal(1, Assert.Single(kicks).ConnId);
        Assert.Equal(2, Assert.Single(h.Tick(120.1).OfType<Kick>()).ConnId);
    }

    [Fact] public void Reused_id_replaces_a_kicked_entry_with_a_fresh_connection()
    {
        var h = Host();
        h.OnConnected(1, 0); h.OnPlayerSpawned(1, "Ece", 0);
        Assert.Single(h.Tick(10.1).OfType<Kick>());          // kicked as modsuz; OnDisconnected was missed

        Assert.Empty(h.OnConnected(1, 20));                  // the id comes back
        Assert.Equal(new GuestInfo(1, "", "", "", "Oyuncu", 0, false, 2), Assert.Single(h.Guests));
        Assert.Empty(h.Tick(139));                           // 120 s clock runs from the new connect time
        var hi = Assert.IsType<SendTo>(Assert.Single(h.OnPlayerSpawned(1, "Can", 139.5)));
        Assert.Equal(MsgType.Hi, hi.Msg.Type);
        Assert.Single(Sent(h.OnMessage(1, In(MsgType.Hello, Hello("Can")), false, 140), MsgType.Welcome));
        Assert.Empty(h.Tick(500));
    }

    [Fact] public void Reused_id_replaces_a_rejected_entry_waiting_for_its_kick()
    {
        var h = Host(); Pending(h, 2, "Eve");
        Assert.Single(Sent(h.OnMessage(2, In(MsgType.Hello, Hello("Eve", game: "0.4.7f12")), false, 1), MsgType.Reject)); // kick due at 3

        Assert.Empty(h.OnConnected(2, 2));
        Assert.Equal(new GuestInfo(2, "", "", "", "Oyuncu", 0, false, 2), Assert.Single(h.Guests));
        Assert.Empty(h.Tick(3.5));                           // the old pending kick went with the old entry
        Assert.Single(h.OnPlayerSpawned(2, "Eve", 4));       // Hi again
        Assert.Single(Sent(h.OnMessage(2, In(MsgType.Hello, Hello("Eve")), false, 5), MsgType.Welcome));
    }

    [Fact] public void Repeated_connect_of_a_live_connection_is_ignored()
    {
        var h = Host(); Join(h, 1, "Ahmet"); h.SetRole(1, TestAccess.Manager); Pending(h, 2, "Ece");
        Assert.Empty(h.OnConnected(1, 50));
        Assert.Empty(h.OnConnected(2, 50));
        Assert.Equal(new[]
        {
            new GuestInfo(1, "Ahmet", "Steam", "1.0.0", "Yönetici", 0, true, 1),
            new GuestInfo(2, "Ece", "", "", "Oyuncu", 0, false, 2),
        }, h.Guests);
        Assert.Equal(2, Assert.Single(h.Tick(10.1).OfType<Kick>()).ConnId);   // still on its first Hello clock
    }

    [Fact] public void Disconnect_logs_accepted_guest_and_forgets_the_connection()
    {
        var h = Host(); Join(h, 1, "Ahmet"); Pending(h, 2, "Ece");
        Assert.Equal(new HostCommand[] { new LogLine("Ahmet ayrıldı.") }, h.OnDisconnected(1));
        Assert.Empty(h.OnDisconnected(2));
        Assert.Empty(h.Guests);
        Assert.Empty(h.OnDisconnected(1));
        Assert.Empty(h.OnMessage(1, Req(1, Bets, "v2"), false, 1));
        Assert.Empty(h.SetByHost(Bets, "v2").OfType<SendTo>());   // nobody left to send to
        Assert.Empty(h.Tick(500));
    }

    // ---- requests ----

    [Fact] public void Player_request_is_refused_manager_request_is_applied_and_broadcast()
    {
        var r = new Rig(); var h = r.Host;
        Join(h, 1, "Ahmet"); Join(h, 2, "Ece"); Pending(h, 3, "Can");

        var refused = h.OnMessage(1, Req(11, Bets, "v2"), false, 1);
        Assert.Equal("Bunu değiştirme yetkin yok.", Error(refused, 1));
        Assert.Equal(11, Read<ResultBody>(((SendTo)refused[0]).Msg).ReqId);
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));

        h.SetRole(1, TestAccess.Manager);
        var applied = h.OnMessage(1, Req(12, Bets, "v2"), false, 2);
        Assert.Equal(4, applied.Count);
        AssertOk(applied, 1, 12);
        var states = Sent(applied, MsgType.State);
        Assert.Equal(new[] { 1, 2 }, states.Select(s => s.ConnId));
        Assert.All(states, s => Assert.Equal(new StateEntry(Bets, 2, "v2"), Read<StateEntry>(s.Msg)));
        Assert.Equal(new StateEntry(Bets, 2, "v2"), Assert.Single(applied.OfType<StateChanged>()).Entry);

        var same = h.OnMessage(1, Req(13, Bets, "v2"), false, 3);   // unchanged value: ok, nothing to broadcast
        Assert.Single(same);
        AssertOk(same, 1, 13);
    }

    [Fact] public void Invalid_value_and_unknown_key_return_errors()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet");
        Assert.Equal("Bilinmeyen ayar.", Error(h.OnMessage(1, Req(1, "x", "1"), false, 1), 1));             // before the role check
        Assert.Equal("Bunu değiştirme yetkin yok.", Error(h.OnMessage(1, Req(2, Bets, "bad"), false, 1), 1)); // role before validation
        h.SetRole(1, TestAccess.Manager);
        Assert.Equal("Geçersiz.", Error(h.OnMessage(1, Req(3, Bets, "bad"), false, 1), 1));
        Assert.Equal("Bilinmeyen ayar.", Error(h.OnMessage(1, Req(4, "x", "1"), false, 1), 1));
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));
        Assert.Null(r.State.Get("x"));
    }

    // ---- actions ----

    [Fact] public void Action_broadcasts_events_to_accepted_guests_only()
    {
        var h = Host(); Join(h, 1, "Ahmet"); Join(h, 2, "Ece"); Pending(h, 3, "Can");
        var cmds = h.OnMessage(1, Act(21, "test", "echo", "hi"), false, 1);
        AssertOk(cmds, 1, 21);
        var events = Sent(cmds, MsgType.Event);
        Assert.Equal(new[] { 1, 2 }, events.Select(e => e.ConnId));
        Assert.All(events, e => AssertEvent("echo", "oyuncu:hi", Read<EventBody>(e.Msg)));
        Assert.DoesNotContain(cmds.OfType<SendTo>(), s => s.ConnId == 3);
        AssertEvent("echo", "oyuncu:hi", Assert.Single(cmds.OfType<LocalEvent>()).Event);   // the host plays too
        Assert.Equal(4, cmds.Count);
    }

    [Fact] public void Action_private_events_go_to_the_sender_and_state_changes_are_broadcast()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet"); Join(h, 2, "Ece");

        var whisper = h.OnMessage(2, Act(31, "test", "whisper", "1500"), false, 1);
        AssertOk(whisper, 2, 31);
        var ev = Assert.Single(Sent(whisper, MsgType.Event));
        Assert.Equal(2, ev.ConnId);
        AssertEvent("whisper", "1500", Read<EventBody>(ev.Msg));
        Assert.Empty(whisper.OfType<LocalEvent>());
        Assert.Equal(2, whisper.Count);

        var set = h.OnMessage(2, Act(32, "test", "set", "v9"), false, 2);
        AssertOk(set, 2, 32);
        var states = Sent(set, MsgType.State);
        Assert.Equal(new[] { 1, 2 }, states.Select(s => s.ConnId));
        Assert.All(states, s => Assert.Equal(new StateEntry(Bets, 2, "v9"), Read<StateEntry>(s.Msg)));
        Assert.Equal(new StateEntry(Bets, 2, "v9"), Assert.Single(set.OfType<StateChanged>()).Entry);
        Assert.Equal(new StateEntry(Bets, 2, "v9"), r.State.Get(Bets));
    }

    [Fact] public void Unknown_forbidden_or_failing_action_returns_error_and_changes_nothing()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet"); Join(h, 2, "Ece");
        Assert.Equal("Bilinmeyen işlem.", Error(h.OnMessage(1, Act(1, "test", "nope", ""), false, 1), 1));
        Assert.Equal("Bilinmeyen işlem.", Error(h.OnMessage(1, Act(2, "slot", "echo", ""), false, 1), 1));
        Assert.Equal("Bunu yapma yetkin yok.", Error(h.OnMessage(1, Act(3, "test", "boss", ""), false, 1), 1));
        h.SetRole(1, TestAccess.Manager);
        Assert.Equal("Bunu yapma yetkin yok.", Error(h.OnMessage(1, Act(4, "test", "boss", ""), false, 1), 1));
        Assert.Equal("Olmaz.", Error(h.OnMessage(1, Act(5, "test", "fail", ""), false, 1), 1));
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));
    }

    // ---- module code that throws ----

    /// <summary>Exactly: a failed Result "Sunucuda hata oluştu." to conn, then the log line.</summary>
    private static void AssertServerError(IReadOnlyList<HostCommand> cmds, int conn, long id, string log)
    {
        Assert.Equal(2, cmds.Count);
        var s = Assert.IsType<SendTo>(cmds[0]);
        Assert.Equal(conn, s.ConnId);
        Assert.Equal(MsgType.Result, s.Msg.Type);
        var r = Read<ResultBody>(s.Msg);
        Assert.False(r.Ok);
        Assert.Equal(id, r.ReqId);
        Assert.Equal("Sunucuda hata oluştu.", r.Error);
        Assert.Equal(new LogLine(log), cmds[1]);
    }

    [Fact] public void Throwing_validator_answers_server_error_logs_it_and_changes_nothing()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet"); Join(h, 2, "Ece");
        h.SetRole(1, TestAccess.Manager);
        const string log = "Modül hatası (slot.bets): InvalidOperationException: kaboom";
        AssertServerError(h.OnMessage(1, Req(41, Bets, "boom"), false, 1), 1, 41, log);
        Assert.Equal(new HostCommand[] { new LogLine(log) }, h.SetByHost(Bets, "boom"));
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));

        // The session keeps working afterwards.
        AssertOk(h.OnMessage(1, Req(42, Bets, "v2"), false, 2), 1, 42);
    }

    [Fact] public void Throwing_action_handler_answers_server_error_logs_it_and_changes_nothing()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet"); Join(h, 2, "Ece");
        const string log = "Modül hatası (test/crash): InvalidOperationException: kaboom";
        AssertServerError(h.OnMessage(1, Act(51, "test", "crash", "x"), false, 1), 1, 51, log);
        Assert.Equal(new HostCommand[] { new LogLine(log) }, h.ActByHost("test", "crash", "x"));
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));

        AssertOk(h.OnMessage(1, Act(52, "test", "echo", "x"), false, 2), 1, 52);
    }

    [Theory]
    [InlineData("null", "Modül hatası (test/shape): geçersiz sonuç: sonuç yok")]
    [InlineData("nobroadcast", "Modül hatası (test/shape): geçersiz sonuç: liste yok")]
    [InlineData("nosender", "Modül hatası (test/shape): geçersiz sonuç: liste yok")]
    [InlineData("nochanges", "Modül hatası (test/shape): geçersiz sonuç: liste yok")]
    [InlineData("nullevent", "Modül hatası (test/shape): geçersiz sonuç: boş olay")]
    [InlineData("nullwhisper", "Modül hatası (test/shape): geçersiz sonuç: boş olay")]
    [InlineData("nodata", "Modül hatası (test/shape): geçersiz sonuç: boş olay")]
    [InlineData("unknownkey", "Modül hatası (test/shape): geçersiz sonuç: bilinmeyen ayar")]
    [InlineData("nullkey", "Modül hatası (test/shape): geçersiz sonuç: bilinmeyen ayar")]
    [InlineData("nullvalue", "Modül hatası (test/shape): geçersiz sonuç: slot.bets değeri geçersiz")]
    [InlineData("invalid", "Modül hatası (test/shape): geçersiz sonuç: slot.bets değeri geçersiz")]
    [InlineData("throws", "Modül hatası (test/shape): InvalidOperationException: kaboom")]
    public void Malformed_action_outcome_answers_server_error_logs_it_and_applies_nothing(string kind, string log)
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet"); Join(h, 2, "Ece");

        // From a guest: only the failed Result and the log line, so no State and no Event went out.
        AssertServerError(h.OnMessage(1, Act(71, "test", "shape", kind), false, 1), 1, 71, log);
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));

        // From the host: only the log line.
        Assert.Equal(new HostCommand[] { new LogLine(log) }, h.ActByHost("test", "shape", kind));
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));
        Assert.Null(r.State.Get("slot.nope"));

        // The session keeps working afterwards.
        AssertOk(h.OnMessage(1, Act(72, "test", "echo", "x"), false, 2), 1, 72);
    }

    [Fact] public void Well_formed_outcome_with_several_changes_is_applied_in_order()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet");
        var cmds = h.OnMessage(1, Act(73, "test", "shape", "fine"), false, 1);
        AssertOk(cmds, 1, 73);
        Assert.Equal(new[] { "x1", "x2" }, cmds.OfType<StateChanged>().Select(c => c.Entry.Value));
        Assert.Equal(new StateEntry(Bets, 3, "x2"), r.State.Get(Bets));
        AssertEvent("shape", "fine", Assert.Single(cmds.OfType<LocalEvent>()).Event);
    }

    [Fact] public void Member_keys_in_a_module_exception_message_are_redacted_from_the_log()
    {
        var h = Host(); Join(h, 1, "Ahmet"); Join(h, 2, "Ece");   // keys k1 and k2

        // The runtime puts the guest's own key into KeyNotFoundException.
        var own = h.OnMessage(1, Act(61, "test", "lookup", ""), false, 1);
        var ownLog = Assert.IsType<LogLine>(own[1]).Text;
        AssertServerError(own, 1, 61, ownLog);
        Assert.DoesNotContain("k1", ownLog);
        Assert.Contains("***", ownLog);
        Assert.StartsWith("Modül hatası (test/lookup): KeyNotFoundException: ", ownLog);

        // Another member's key known to the registry is redacted too.
        var other = h.OnMessage(1, Act(62, "test", "leak", "k2"), false, 1);
        AssertServerError(other, 1, 62, "Modül hatası (test/leak): KeyNotFoundException: no balance for ***");

        // The host's own action has MemberKey "": nothing to redact, still no exception.
        var host = Assert.IsType<LogLine>(Assert.Single(h.ActByHost("test", "lookup", ""))).Text;
        Assert.StartsWith("Modül hatası (test/lookup): KeyNotFoundException: ", host);
    }

    [Fact] public void Host_action_runs_as_owner_and_returns_local_event()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet"); Join(h, 2, "Ece"); Pending(h, 3, "Can");
        var cmds = h.ActByHost("test", "echo", "x");
        AssertEvent("echo", "admin:x", Assert.Single(cmds.OfType<LocalEvent>()).Event);
        var events = Sent(cmds, MsgType.Event);
        Assert.Equal(new[] { 1, 2 }, events.Select(e => e.ConnId));
        Assert.All(events, e => AssertEvent("echo", "admin:x", Read<EventBody>(e.Msg)));
        Assert.Equal(3, cmds.Count);                                   // no Result for the host

        AssertEvent("boss", "b", Assert.Single(h.ActByHost("test", "boss", "b").OfType<LocalEvent>()).Event);

        var whisper = h.ActByHost("test", "whisper", "w");             // private events stay local
        AssertEvent("whisper", "w", Assert.IsType<LocalEvent>(Assert.Single(whisper)).Event);

        var set = h.ActByHost("test", "set", "v5");
        Assert.Equal(new[] { 1, 2 }, Sent(set, MsgType.State).Select(s => s.ConnId));
        Assert.Equal(new StateEntry(Bets, 2, "v5"), Assert.Single(set.OfType<StateChanged>()).Entry);

        Assert.Equal(new HostCommand[] { new LogLine("Bilinmeyen işlem.") }, h.ActByHost("test", "nope", ""));
        Assert.Equal(new HostCommand[] { new LogLine("Olmaz.") }, h.ActByHost("test", "fail", ""));
        Assert.Equal(new StateEntry(Bets, 2, "v5"), r.State.Get(Bets));
    }

    // ---- host-side changes ----

    [Fact] public void SetRole_resends_welcome_with_same_key()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet");
        var cmds = h.SetRole(1, TestAccess.Manager);
        Assert.Equal(2, cmds.Count);
        var w = Assert.Single(Sent(cmds, MsgType.Welcome));
        Assert.Equal(1, w.ConnId);
        var body = Read<WelcomeBody>(w.Msg);
        Assert.Equal(TestAccess.Manager, body.RoleId);
        Assert.Equal("k1", body.MemberKey);
        Assert.Equal("w1", body.WorldId);
        Assert.Equal(new[] { new StateEntry(Bets, 1, "default") }, body.Snapshot);
        Assert.Single(cmds.OfType<UsersChanged>());
        Assert.Equal(TestAccess.Manager, r.Members.RoleOf("k1").Id);

        Assert.Empty(h.SetRole(1, TestAccess.Admin));                      // the host is the only Owner
        Assert.Equal(TestAccess.Manager, r.Members.RoleOf("k1").Id);
        Pending(h, 2, "Ece");
        Assert.Empty(h.SetRole(2, TestAccess.Manager));                    // not accepted yet
    }

    [Fact] public void Host_change_is_sent_to_every_accepted_guest_with_increasing_revision()
    {
        var h = Host(); Join(h, 1, "Ahmet"); Join(h, 2, "Ece"); Pending(h, 3, "Can");
        var first = h.SetByHost(Bets, "v2");
        Assert.Equal(3, first.Count);
        var states = Sent(first, MsgType.State);
        Assert.Equal(new[] { 1, 2 }, states.Select(s => s.ConnId));
        Assert.All(states, s => Assert.Equal(new StateEntry(Bets, 2, "v2"), Read<StateEntry>(s.Msg)));
        Assert.Equal(new StateChanged(new StateEntry(Bets, 2, "v2")), Assert.Single(first.OfType<StateChanged>()));

        var second = h.SetByHost(Bets, "v3");
        Assert.All(Sent(second, MsgType.State), s => Assert.Equal(3, Read<StateEntry>(s.Msg).Rev));
        Assert.Equal(3, Assert.Single(second.OfType<StateChanged>()).Entry.Rev);
    }

    [Fact] public void Host_change_with_unknown_key_or_invalid_value_only_logs_the_reason()
    {
        var r = new Rig(); var h = r.Host; Join(h, 1, "Ahmet");
        Assert.Equal(new HostCommand[] { new LogLine("Bilinmeyen ayar.") }, h.SetByHost("x", "1"));
        Assert.Equal(new HostCommand[] { new LogLine("Geçersiz.") }, h.SetByHost(Bets, "bad"));
        Assert.Empty(h.SetByHost(Bets, "default"));                  // valid but unchanged
        Assert.Equal(new StateEntry(Bets, 1, "default"), r.State.Get(Bets));
        Assert.Null(r.State.Get("x"));
    }

    // ---- guests and sequence ----

    [Fact] public void Guests_list_shows_role_platform_and_rtt()
    {
        var h = Host();
        Join(h, 1, "Ahmet");
        h.SetRole(1, TestAccess.Manager);
        Assert.Empty(h.OnMessage(1, In(MsgType.Ping, new PingBody { RttMs = 42 }), false, 1));
        Pending(h, 2, "Ece");
        h.OnConnected(3, 0);
        Assert.Equal(new[]
        {
            new GuestInfo(1, "Ahmet", "Steam", "1.0.0", "Yönetici", 42, true, 1),
            new GuestInfo(2, "Ece", "", "", "Oyuncu", 0, false, 2),
            new GuestInfo(3, "", "", "", "Oyuncu", 0, false, 3),
        }, h.Guests);

        h.OnMessage(1, In(MsgType.Ping, new PingBody { RttMs = -5 }), false, 2);
        Assert.Equal(0, h.Guests[0].RttMs);
    }

    [Fact] public void Every_outgoing_message_takes_the_next_sequence_number()
    {
        var h = Host();
        var all = new List<HostCommand>();
        h.OnConnected(1, 0); all.AddRange(h.OnPlayerSpawned(1, "Ahmet", 0));
        all.AddRange(h.OnMessage(1, In(MsgType.Hello, Hello("Ahmet")), false, 1));
        h.OnConnected(2, 0); all.AddRange(h.OnPlayerSpawned(2, "Ece", 0));
        all.AddRange(h.OnMessage(2, In(MsgType.Hello, Hello("Ece")), false, 1));
        all.AddRange(h.SetByHost(Bets, "v2"));
        all.AddRange(h.ActByHost("test", "echo", "x"));
        var sent = all.OfType<SendTo>().ToList();
        Assert.Equal(8, sent.Count);   // Hi, Welcome, Hi, Welcome, State x2, Event x2
        Assert.Equal(Enumerable.Range(1, 8).Select(i => (long)i), sent.Select(s => s.Msg.Seq));
        Assert.All(sent, s => Assert.Equal(Dir.ToClient, s.Msg.Dir));
    }

    [Fact] public void SetRole_never_sends_another_members_key()
    {
        var h = Host(); Join(h, 1, "Ahmet"); Join(h, 2, "Ece");      // keys k1 and k2

        var toAhmet = h.SetRole(1, TestAccess.Manager);
        Assert.Equal("k1", Read<WelcomeBody>(Assert.Single(Sent(toAhmet, MsgType.Welcome)).Msg).MemberKey);
        Assert.All(toAhmet.OfType<SendTo>(), s =>
        {
            Assert.Equal(1, s.ConnId);
            Assert.DoesNotContain("k2", s.Msg.Body);
        });

        var toEce = h.SetRole(2, TestAccess.Manager);
        Assert.Equal("k2", Read<WelcomeBody>(Assert.Single(Sent(toEce, MsgType.Welcome)).Msg).MemberKey);
        Assert.All(toEce.OfType<SendTo>(), s =>
        {
            Assert.Equal(2, s.ConnId);
            Assert.DoesNotContain("k1", s.Msg.Body);
        });
    }

    // ---- names ----

    [Fact] public void Hello_name_stands_in_for_an_empty_or_placeholder_spawn_name()
    {
        var h = Host();
        Pending(h, 1, "Player");                                     // an IP guest has no platform name on the host
        var joined = h.OnMessage(1, In(MsgType.Hello, Hello("Ahmet")), false, 1);
        Assert.Contains(new LogLine("Ahmet katıldı (Steam, CandyLoader 1.0.0)"), joined);
        Assert.Equal("Ahmet", Assert.Single(h.Guests).Name);
        Assert.Equal(new HostCommand[] { new LogLine("Ahmet ayrıldı.") }, h.OnDisconnected(1));

        Pending(h, 2, "");
        h.OnMessage(2, In(MsgType.Hello, Hello("Ece")), false, 1);
        Assert.Equal("Ece", Assert.Single(h.Guests).Name);

        Pending(h, 3, "Can");                                        // a real spawn name wins
        h.OnMessage(3, In(MsgType.Hello, Hello("Someone")), false, 1);
        Assert.Equal("Can", h.Guests.Single(g => g.ConnId == 3).Name);

        Pending(h, 4, "Player");                                     // no Hello: the spawn name stays
        Assert.Equal(new LogLine("Player modsuz olduğu için çıkarıldı."), Assert.Single(h.Tick(10.1).OfType<LogLine>()));
    }

    // ---- full world ----

    [Fact] public void Ip_hello_is_turned_away_while_the_world_is_full()
    {
        var h = new Rig(password: "483921", playerLimit: 3).Host;   // the host and two guests
        Join(h, 1, "Ahmet");                                        // platform guest
        Pending(h, 2, "Ece");
        Assert.Single(Sent(h.OnMessage(2, In(MsgType.Hello, Hello("Ece", password: "483921")), true, 1), MsgType.Welcome));

        Pending(h, 3, "Can");
        var full = h.OnMessage(3, In(MsgType.Hello, Hello("Can", password: "483921")), true, 2);
        Assert.Equal("Sunucu dolu.", Read<RejectBody>(Assert.Single(Sent(full, MsgType.Reject)).Msg).Reason);
        Assert.Equal(new LogLine("Can reddedildi: Sunucu dolu."), Assert.Single(full.OfType<LogLine>()));
        Assert.Equal(new HostCommand[] { new Kick(3, "Sunucu dolu.") }, h.Tick(4.1));

        Pending(h, 4, "Deniz");                                     // the platform gate is the game's own business
        Assert.Single(Sent(h.OnMessage(4, In(MsgType.Hello, Hello("Deniz")), false, 5), MsgType.Welcome));

        h.OnDisconnected(1); h.OnDisconnected(3); h.OnDisconnected(4);
        Pending(h, 5, "Eren");                                      // a slot is free again
        Assert.Single(Sent(h.OnMessage(5, In(MsgType.Hello, Hello("Eren", password: "483921")), true, 6), MsgType.Welcome));
    }

    // ---- unauthenticated IP-gate endings ----

    [Fact] public void Five_unauthenticated_ip_endings_within_ten_minutes_close_the_gate()
    {
        var h = new Rig(password: "483921").Host;

        h.OnConnected(1, 0, viaIpGate: true);                       // never spawns: 120 s kick
        Assert.Empty(h.Tick(120.1).OfType<CloseGate>());
        h.OnDisconnected(1);

        h.OnConnected(2, 130, viaIpGate: true);                     // spawns, never says Hello: modless kick
        h.OnPlayerSpawned(2, "Player", 130);
        Assert.Empty(h.Tick(140.1).OfType<CloseGate>());
        h.OnDisconnected(2);

        h.OnConnected(3, 150, viaIpGate: true);                     // wrong password
        h.OnPlayerSpawned(3, "Player", 150);
        Assert.Empty(h.OnMessage(3, In(MsgType.Hello, Hello("Eve", password: "000000")), true, 151).OfType<CloseGate>());
        Assert.Empty(h.Tick(153.1).OfType<CloseGate>());            // its kick is not counted twice
        h.OnDisconnected(3);

        h.OnConnected(4, 160, viaIpGate: true);                     // wrong password, leaves before its kick
        h.OnPlayerSpawned(4, "Player", 160);
        Assert.Empty(h.OnMessage(4, In(MsgType.Hello, Hello("Eve", password: "000000")), true, 161).OfType<CloseGate>());
        h.OnDisconnected(4);

        h.OnConnected(5, 170, viaIpGate: true);                     // the fifth
        const string reason = "5 numaralı bağlantı 120 saniyede oyuna girmedi, çıkarıldı.";
        Assert.Equal(new HostCommand[] { new Kick(5, reason), new LogLine(reason), new CloseGate() }, h.Tick(290.1));
    }

    [Fact] public void Platform_guests_accepted_guests_and_other_rejects_never_close_the_gate()
    {
        var h = new Rig(password: "483921").Host;
        var all = new List<HostCommand>();

        for (int i = 1; i <= 5; i++) h.OnConnected(i, 0);           // platform, never spawn
        all.AddRange(h.Tick(120.1));
        for (int i = 6; i <= 10; i++) { h.OnConnected(i, 130); h.OnPlayerSpawned(i, "Ece", 130); }   // platform, modless
        all.AddRange(h.Tick(140.1));
        for (int i = 11; i <= 15; i++)                              // IP, right password, other game version
        {
            h.OnConnected(i, 150, viaIpGate: true);
            h.OnPlayerSpawned(i, "Can", 150);
            all.AddRange(h.OnMessage(i, In(MsgType.Hello, Hello("Can", game: "0.4.7f12", password: "483921")), true, 151));
        }
        all.AddRange(h.Tick(153.1));
        for (int i = 16; i <= 20; i++)                              // IP, accepted before spawning, then never spawn
        {
            h.OnConnected(i, 160, viaIpGate: true);
            all.AddRange(h.OnMessage(i, In(MsgType.Hello, Hello("Deniz", password: "483921")), true, 161));
        }
        all.AddRange(h.Tick(280.1));

        Assert.Equal(20, all.OfType<Kick>().Count());
        Assert.Empty(all.OfType<CloseGate>());
    }

    [Fact] public void Reopening_the_gate_starts_the_count_over_but_a_new_password_does_not()
    {
        var h = Host();                                              // gate closed: no password
        h.UpdateFacts(Facts(Modules(), "111111"));                   // opened
        for (int i = 1; i <= 4; i++) h.OnConnected(i, 0, viaIpGate: true);
        Assert.Empty(h.Tick(120.1).OfType<CloseGate>());
        for (int i = 1; i <= 4; i++) h.OnDisconnected(i);

        h.UpdateFacts(Facts(Modules(), null));                       // closed
        h.UpdateFacts(Facts(Modules(), "222222"));                   // opened again
        for (int i = 5; i <= 8; i++) h.OnConnected(i, 130, viaIpGate: true);
        Assert.Empty(h.Tick(250.1).OfType<CloseGate>());
        for (int i = 5; i <= 8; i++) h.OnDisconnected(i);

        h.UpdateFacts(Facts(Modules(), "333333"));                   // "Kodu yenile": the same opening
        h.OnConnected(9, 260, viaIpGate: true);
        Assert.Single(h.Tick(380.1).OfType<CloseGate>());
    }

    // ---- module set ----

    [Fact] public void Module_set_lists_versions_and_names_finds_specs_and_seeds_only_missing_keys()
    {
        var m = Modules();
        var versions = m.Versions();
        Assert.Equal(2, versions.Count);
        Assert.Equal(1, versions["slot"]);
        Assert.Equal(1, versions["test"]);
        var names = m.Names();
        Assert.Equal(2, names.Count);
        Assert.Equal("Slot", names["slot"]);
        Assert.Equal("Test", names["test"]);

        Assert.Equal(SlotNet.FeatureEditBets, m.FindKey(Bets)!.EditFeature);
        Assert.Null(m.FindKey("x"));
        Assert.Equal("", m.FindAction("test", "boss")!.Feature);
        Assert.Null(m.FindAction("slot", "boss"));
        Assert.Null(m.FindAction("test", "nope"));

        var fresh = new WorldState();
        m.SeedDefaults(fresh);
        Assert.Equal(new[] { new StateEntry(Bets, 1, "default") }, fresh.Snapshot());

        var kept = new WorldState();
        kept.Set(Bets, "a"); kept.Set(Bets, "b");
        m.SeedDefaults(kept);
        Assert.Equal(new StateEntry(Bets, 2, "b"), kept.Get(Bets));
    }
}
