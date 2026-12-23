using System.Collections.Generic;
using System.Linq;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class ClientSessionTests
{
    private const string VanillaText = "Bu sunucuda CandyLoader yok; modlu özellikler bu oyunda kapalı.";

    // ---- fixture ----

    private static ClientSession Client(string? password = "483921") =>
        new(new HelloBody
        {
            Protocol = Protocol.Version,
            ModVersion = "1.0",
            GameVersion = "0.4.8f8",
            Platform = "Steam",
            PlayerCode = "pc1",
            PlayerName = "Misafir",
            Modules = new Dictionary<string, int> { ["slot"] = 1 },
        }, w => w == "w1" ? "k1" : null, password);

    private static NetMessage FromHost<T>(MsgType type, T body, long seq = 1) =>
        new(Dir.ToClient, type, seq, Json.Write(body));

    private static NetMessage Hi(string world = "w1") =>
        FromHost(MsgType.Hi, new HiBody { Protocol = Protocol.Version, WorldId = world });

    private static NetMessage Welcome(string role, params StateEntry[] snapshot) =>
        FromHost(MsgType.Welcome, new WelcomeBody
        {
            RoleId = role, RoleName = ScheduleAccess.Catalog.RoleName(role), Features = TestAccess.New().FeaturesOf(role).ToList(),
            MemberKey = "k1", WorldId = "w1", Snapshot = snapshot.ToList(),
        });

    private static NetMessage State(string key, long rev, string value) =>
        FromHost(MsgType.State, new StateEntry(key, rev, value));

    private static NetMessage Result(long id, bool ok, string? error = null) =>
        FromHost(MsgType.Result, new ResultBody { ReqId = id, Ok = ok, Error = error });

    private static ClientSession Joined(string role = TestAccess.Player, double now = 0, params StateEntry[] snapshot)
    {
        var c = Client();
        c.OnLocalPlayerSpawned(now);
        c.OnMessage(Hi(), now);
        c.OnMessage(Welcome(role, snapshot), now);
        Assert.Equal(ClientPhase.Joined, c.Phase);
        return c;
    }

    // ---- Hi / Hello ----

    [Fact]
    public void Hi_is_answered_with_hello_carrying_this_worlds_key_and_password()
    {
        var c = Client();
        c.OnLocalPlayerSpawned(0);
        var cmds = c.OnMessage(Hi("w1"), 1);

        var send = Assert.Single(cmds.OfType<SendToServer>());
        Assert.Equal(Dir.ToServer, send.Msg.Dir);
        Assert.Equal(MsgType.Hello, send.Msg.Type);
        Assert.True(Json.TryRead<HelloBody>(send.Msg.Body, out var hello));
        Assert.Equal("k1", hello!.MemberKey);
        Assert.Equal("483921", hello.InvitePassword);
        Assert.Equal("Misafir", hello.PlayerName);
        Assert.Equal("Steam", hello.Platform);
        Assert.Equal(1, hello.Modules["slot"]);
    }

    [Fact]
    public void Hi_for_an_unknown_world_sends_hello_without_a_key()
    {
        var c = Client(password: null);
        c.OnLocalPlayerSpawned(0);
        var send = c.OnMessage(Hi("other"), 1).OfType<SendToServer>().Single();
        Assert.True(Json.TryRead<HelloBody>(send.Msg.Body, out var hello));
        Assert.Null(hello!.MemberKey);
        Assert.Null(hello.InvitePassword);
    }

    [Fact]
    public void Hi_arriving_before_the_local_player_spawned_is_answered_and_spawn_still_works()
    {
        var c = Client();
        Assert.Equal(ClientPhase.Idle, c.Phase);
        var cmds = c.OnMessage(Hi(), 0.5);
        Assert.Single(cmds.OfType<SendToServer>());

        c.OnMessage(Welcome(TestAccess.Player), 1);
        Assert.Equal(ClientPhase.Joined, c.Phase);
        // Spawning after joining does nothing: no vanilla timeout later.
        Assert.Empty(c.OnLocalPlayerSpawned(2));
        Assert.Empty(c.Tick(30, 0).OfType<ResetToVanilla>());
        Assert.Equal(ClientPhase.Joined, c.Phase);
    }

    [Fact]
    public void Spawn_starts_the_timer_only_in_idle()
    {
        var c = Client();
        c.OnLocalPlayerSpawned(0);
        Assert.Equal(ClientPhase.WaitingForHi, c.Phase);
        c.OnLocalPlayerSpawned(8); // a second spawn must not restart the clock
        Assert.Single(c.Tick(10.1, 0).OfType<ResetToVanilla>());
    }

    [Fact]
    public void Late_hi_after_vanilla_host_still_joins_and_applies_state()
    {
        var c = Client();
        c.OnLocalPlayerSpawned(0);
        c.Tick(10.1, 0);
        Assert.Equal(ClientPhase.VanillaHost, c.Phase);

        var cmds = c.OnMessage(Hi(), 11);
        Assert.Single(cmds.OfType<SendToServer>());
        Assert.Equal(ClientPhase.VanillaHost, c.Phase);

        var joined = c.OnMessage(Welcome(TestAccess.Manager, new StateEntry("slot.bets", 4, "v4")), 11.5);
        Assert.Equal(ClientPhase.Joined, c.Phase);
        Assert.Equal(TestAccess.Manager, c.RoleId);
        Assert.Contains(joined.OfType<ApplyState>(), a => a.Entry == new StateEntry("slot.bets", 4, "v4"));
        Assert.Equal("v4", c.StateValue("slot.bets"));
    }

    [Fact]
    public void Hi_in_joined_or_rejected_is_ignored()
    {
        var joined = Joined();
        Assert.Empty(joined.OnMessage(Hi(), 5));

        var r = Client();
        r.OnLocalPlayerSpawned(0);
        r.OnMessage(FromHost(MsgType.Reject, new RejectBody { Reason = "Şifre yanlış." }), 1);
        Assert.Equal(ClientPhase.Rejected, r.Phase);
        Assert.Empty(r.OnMessage(Hi(), 2));
        Assert.Equal(ClientPhase.Rejected, r.Phase);
    }

    // ---- timeouts ----

    [Fact]
    public void No_hi_within_ten_seconds_means_vanilla_host()
    {
        var c = Client(); c.OnLocalPlayerSpawned(0);
        Assert.Empty(c.Tick(9.9, 0).OfType<ResetToVanilla>());
        var cmds = c.Tick(10.1, 0);
        Assert.Single(cmds.OfType<ResetToVanilla>());
        Assert.Contains(cmds.OfType<ShowStatus>(), s => s.Text == VanillaText);
        Assert.Equal(ClientPhase.VanillaHost, c.Phase);
        // Only once.
        Assert.Empty(c.Tick(20, 0).OfType<ResetToVanilla>());
    }

    [Fact]
    public void Idle_without_spawn_never_times_out()
    {
        var c = Client();
        Assert.Empty(c.Tick(100, 0));
        Assert.Equal(ClientPhase.Idle, c.Phase);
    }

    // ---- Welcome / Reject ----

    [Fact]
    public void Welcome_applies_snapshot_and_stores_key()
    {
        var c = Client();
        c.OnLocalPlayerSpawned(0);
        var cmds = c.OnMessage(Welcome(TestAccess.Manager,
            new StateEntry("slot.bets", 2, "a"), new StateEntry("other", 1, "b")), 1);

        Assert.Equal(ClientPhase.Joined, c.Phase);
        Assert.Equal(TestAccess.Manager, c.RoleId);
        Assert.Equal("w1", c.WorldId);
        var store = Assert.Single(cmds.OfType<StoreMemberKey>());
        Assert.Equal("w1", store.WorldId);
        Assert.Equal("k1", store.MemberKey);
        Assert.Equal(2, cmds.OfType<ApplyState>().Count());
        Assert.Contains(cmds.OfType<ShowStatus>(), s => s.Text == "Sunucuya bağlandın.");
        Assert.Equal("a", c.StateValue("slot.bets"));
        Assert.Null(c.StateValue("missing"));
    }

    [Fact]
    public void Reject_sets_rejected_and_shows_the_reason()
    {
        var c = Client();
        c.OnLocalPlayerSpawned(0);
        var cmds = c.OnMessage(FromHost(MsgType.Reject, new RejectBody { Reason = "Şifre yanlış." }), 1);
        Assert.Equal(ClientPhase.Rejected, c.Phase);
        Assert.Contains(cmds.OfType<ShowStatus>(), s => s.Text == "Şifre yanlış.");
        // The vanilla timer must not turn a rejection into a vanilla host.
        Assert.Empty(c.Tick(30, 0).OfType<ResetToVanilla>());
        Assert.Equal(ClientPhase.Rejected, c.Phase);
    }

    [Fact]
    public void Second_welcome_changes_role_without_reapplying_old_state()
    {
        var c = Joined(TestAccess.Player, 0, new StateEntry("slot.bets", 2, "a"));
        var cmds = c.OnMessage(Welcome(TestAccess.Manager, new StateEntry("slot.bets", 2, "a")), 3);
        Assert.Equal(TestAccess.Manager, c.RoleId);
        Assert.Equal(new AccessChanged("Yönetici", true), Assert.Single(cmds.OfType<AccessChanged>()));
        Assert.Empty(cmds.OfType<ApplyState>());
        Assert.Empty(cmds.OfType<StoreMemberKey>());
    }

    [Fact]
    public void Second_welcome_applies_newer_entries_only()
    {
        var c = Joined(TestAccess.Player, 0, new StateEntry("slot.bets", 2, "a"));
        var cmds = c.OnMessage(Welcome(TestAccess.Manager,
            new StateEntry("slot.bets", 3, "b"), new StateEntry("new", 1, "n")), 3);
        Assert.Equal(2, cmds.OfType<ApplyState>().Count());
        Assert.Equal("b", c.StateValue("slot.bets"));
    }

    // ---- State ----

    [Fact]
    public void Stale_state_after_newer_state_is_not_applied()
    {
        var c = Joined();
        var first = c.OnMessage(State("slot.bets", 3, "new"), 1);
        var second = c.OnMessage(State("slot.bets", 2, "old"), 2);
        Assert.Single(first.OfType<ApplyState>());
        Assert.Empty(second.OfType<ApplyState>());
        Assert.Equal("new", c.StateValue("slot.bets"));
    }

    [Fact]
    public void Event_is_passed_through_when_joined()
    {
        var c = Joined();
        var cmds = c.OnMessage(FromHost(MsgType.Event, new EventBody { Module = "slot", Name = "spin", Data = "x" }), 1);
        var ev = Assert.Single(cmds.OfType<EventReceived>());
        Assert.Equal("spin", ev.Event.Name);
    }

    // ---- requests and actions ----

    [Fact]
    public void Request_is_sent_and_result_finishes_it()
    {
        var c = Joined(TestAccess.Manager);
        var cmds = c.RequestChange("slot.bets", "100", 1, out var id);
        var send = Assert.Single(cmds.OfType<SendToServer>());
        Assert.Equal(MsgType.Request, send.Msg.Type);
        Assert.Equal(Dir.ToServer, send.Msg.Dir);
        Assert.True(Json.TryRead<RequestBody>(send.Msg.Body, out var body));
        Assert.Equal(id, body!.ReqId);
        Assert.Equal("slot.bets", body.Key);
        Assert.Equal("100", body.Value);

        var done = c.OnMessage(Result(id, true), 2);
        var fin = Assert.Single(done.OfType<RequestFinished>());
        Assert.Equal(new RequestFinished(id, true, null), fin);
        // No timeout afterwards.
        Assert.Empty(c.Tick(20, 0).OfType<RequestFinished>());
    }

    [Fact]
    public void Failed_result_carries_the_error()
    {
        var c = Joined();
        c.RequestChange("slot.bets", "1", 1, out var id);
        var fin = c.OnMessage(Result(id, false, "Bunu değiştirme yetkin yok."), 2).OfType<RequestFinished>().Single();
        Assert.False(fin.Ok);
        Assert.Equal("Bunu değiştirme yetkin yok.", fin.Error);
    }

    [Fact]
    public void Requests_and_actions_share_one_id_counter_starting_at_one()
    {
        var c = Joined();
        c.RequestChange("slot.bets", "1", 1, out var a);
        c.SendAction("slot", "spin", "{}", 1, out var b);
        c.RequestChange("slot.bets", "2", 1, out var d);
        Assert.Equal(new long[] { 1, 2, 3 }, new[] { a, b, d });
    }

    [Fact]
    public void Action_is_sent_with_its_id_and_answered_by_result()
    {
        var c = Joined();
        var cmds = c.SendAction("slot", "spin", "payload", 1, out var id);
        var send = Assert.Single(cmds.OfType<SendToServer>());
        Assert.Equal(MsgType.Action, send.Msg.Type);
        Assert.True(Json.TryRead<ActionBody>(send.Msg.Body, out var body));
        Assert.Equal(id, body!.ActId);
        Assert.Equal("slot", body.Module);
        Assert.Equal("spin", body.Name);
        Assert.Equal("payload", body.Data);

        Assert.Equal(new RequestFinished(id, true, null),
            Assert.Single(c.OnMessage(Result(id, true), 2).OfType<RequestFinished>()));
    }

    [Fact]
    public void Request_without_answer_times_out_after_five_seconds()
    {
        var c = Joined();
        c.RequestChange("slot.bets", "1", 10, out var id);
        Assert.Empty(c.Tick(14.9, 0).OfType<RequestFinished>());
        var fin = Assert.Single(c.Tick(15.1, 0).OfType<RequestFinished>());
        Assert.Equal(new RequestFinished(id, false, "Cevap gelmedi."), fin);
        // Reported once; a late result is ignored.
        Assert.Empty(c.Tick(16, 0).OfType<RequestFinished>());
        Assert.Empty(c.OnMessage(Result(id, true), 17));
    }

    [Fact]
    public void Action_without_answer_times_out_after_five_seconds()
    {
        var c = Joined();
        c.SendAction("slot", "spin", "", 10, out var id);
        Assert.Equal(new RequestFinished(id, false, "Cevap gelmedi."),
            Assert.Single(c.Tick(15.1, 0).OfType<RequestFinished>()));
    }

    [Fact]
    public void Request_before_joining_fails_immediately()
    {
        var c = Client();
        var cmds = c.RequestChange("slot.bets", "1", 0, out var id);
        Assert.Empty(cmds.OfType<SendToServer>());
        Assert.Equal(new RequestFinished(id, false, "Sunucuya bağlı değilsin."), Assert.Single(cmds.OfType<RequestFinished>()));

        var act = c.SendAction("slot", "spin", "", 0, out var id2);
        Assert.Empty(act.OfType<SendToServer>());
        Assert.Equal(new RequestFinished(id2, false, "Sunucuya bağlı değilsin."), Assert.Single(act.OfType<RequestFinished>()));
        Assert.NotEqual(id, id2);
    }

    // ---- ping ----

    [Fact]
    public void Ping_is_sent_every_five_seconds_while_joined()
    {
        var c = Joined(TestAccess.Player, 0);
        Assert.Empty(c.Tick(4.9, 20).OfType<SendToServer>());
        var p1 = Assert.Single(c.Tick(5.1, 42).OfType<SendToServer>());
        Assert.Equal(MsgType.Ping, p1.Msg.Type);
        Assert.Equal(Dir.ToServer, p1.Msg.Dir);
        Assert.True(Json.TryRead<PingBody>(p1.Msg.Body, out var ping));
        Assert.Equal(42, ping!.RttMs);
        Assert.Empty(c.Tick(9, 0).OfType<SendToServer>());
        Assert.Single(c.Tick(10.2, 0).OfType<SendToServer>());
    }

    [Fact]
    public void No_ping_before_joined()
    {
        var c = Client();
        c.OnLocalPlayerSpawned(0);
        Assert.Empty(c.Tick(6, 0).OfType<SendToServer>());
    }

    // ---- garbage ----

    [Fact]
    public void Messages_to_server_are_ignored()
    {
        var c = Client();
        c.OnLocalPlayerSpawned(0);
        var cmds = c.OnMessage(new NetMessage(Dir.ToServer, MsgType.Hi, 1, Json.Write(new HiBody { WorldId = "w1" })), 1);
        Assert.Empty(cmds);
        Assert.Equal(ClientPhase.WaitingForHi, c.Phase);
    }

    [Fact]
    public void State_event_and_result_before_joined_are_ignored()
    {
        var c = Client();
        c.OnLocalPlayerSpawned(0);
        Assert.Empty(c.OnMessage(State("slot.bets", 1, "x"), 1));
        Assert.Empty(c.OnMessage(FromHost(MsgType.Event, new EventBody { Module = "m", Name = "n", Data = "d" }), 1));
        Assert.Empty(c.OnMessage(Result(1, true), 1));
        Assert.Null(c.StateValue("slot.bets"));
    }

    [Fact]
    public void Result_for_an_unknown_id_is_ignored()
    {
        var c = Joined();
        Assert.Empty(c.OnMessage(Result(99, true), 1));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"Snapshot\":null,\"MemberKey\":null,\"WorldId\":null}")]
    public void Garbage_bodies_never_throw_or_change_state(string body)
    {
        foreach (var type in new[] { MsgType.Hi, MsgType.Welcome, MsgType.Reject, MsgType.State, MsgType.Result, MsgType.Event })
        {
            var c = Joined(TestAccess.Player, 0, new StateEntry("slot.bets", 2, "a"));
            c.RequestChange("slot.bets", "1", 0, out _);
            var ex = Record.Exception(() => c.OnMessage(new NetMessage(Dir.ToClient, type, 1, body), 1));
            Assert.Null(ex);
            Assert.Equal(ClientPhase.Joined, c.Phase);
            Assert.Equal("a", c.StateValue("slot.bets"));
        }
    }

    [Fact]
    public void Garbage_welcome_and_reject_do_not_move_a_waiting_client()
    {
        foreach (var type in new[] { MsgType.Welcome, MsgType.Reject })
        {
            var c = Client();
            c.OnLocalPlayerSpawned(0);
            Assert.Empty(c.OnMessage(new NetMessage(Dir.ToClient, type, 1, "{\"Snapshot\":null,\"MemberKey\":null,\"Reason\":null}"), 1));
            Assert.Equal(ClientPhase.WaitingForHi, c.Phase);
        }
    }

    [Fact]
    public void Null_message_is_ignored()
    {
        var c = Client();
        Assert.Empty(c.OnMessage(null!, 0));
    }

    [Fact]
    public void Hello_says_that_this_version_has_the_room_and_a_refusal_carries_its_reason()
    {
        var c = new ClientSession(new HelloBody { Protocol = Protocol.Version }, _ => null, null);
        c.OnLocalPlayerSpawned(0);
        var hi = c.OnMessage(new NetMessage(Dir.ToClient, MsgType.Hi, 1, Json.Write(new HiBody { Protocol = Protocol.Version, WorldId = "w" })), 0);
        Assert.True(Json.TryRead<HelloBody>(Assert.IsType<SendToServer>(Assert.Single(hi)).Msg.Body, out var hello));
        Assert.Contains(RoomNet.Id, hello!.Supports);
        var no = c.OnMessage(new NetMessage(Dir.ToClient, MsgType.Reject, 2, Json.Write(new RejectBody { Reason = "Yasaklısın: x" })), 1);
        Assert.Equal(new Refused("Yasaklısın: x"), Assert.Single(no.OfType<Refused>()));
    }
}
