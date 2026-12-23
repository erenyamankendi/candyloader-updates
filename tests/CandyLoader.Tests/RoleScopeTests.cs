using CandyLoader.Access.Application;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

/// <summary>Roles and permissions with both peers in memory. No game, save directory or socket is opened.</summary>
public sealed class RoleScopeTests
{
    private sealed record Peer(int Id, ClientSession Client, string Key);

    private readonly ModuleSet _modules = new(new[] {
        SlotNet.Module(SlotNet.Encode(5, 100), () => null),
        PlinkoNet.Spec(_ => 0, () => 0)
    });
    private readonly MemoryStore _store = new();
    private int _issued;
    private double _now;

    /// <summary>What starting a host does: any world, with the users this installation has stored.</summary>
    private HostSession Open(WorldState state)
    {
        _modules.SeedDefaults(state);
        var access = new AccessService(ScheduleAccess.Catalog, _store, () => "test-secret-" + ++_issued);
        var facts = new ServerFacts(Protocol.Version, "0.4.7f12", _modules.Versions(), _modules.Names(), null, 4);
        access.TrySave(0, out _);
        _access = access;
        return new HostSession(_modules, state, access, facts, TestAccess.Room());
    }

    private AccessService _access = null!;

    private Peer Join(HostSession host, int id, string? key = null, string name = "Test")
    {
        _now += 1;
        string? realm = null;
        var guest = new ClientSession(new HelloBody
        {
            Protocol = Protocol.Version, GameVersion = "0.4.7f12", Platform = "Steam",
            Modules = _modules.Versions(), ModVersion = "0.1.1-fixlab.11", PlayerName = name, PlayerCode = "test-player"
        }, r => { realm = r; return r == _access.RealmId ? key : null; }, null);
        host.OnConnected(id, _now);
        guest.OnLocalPlayerSpawned(_now);
        var hi = host.OnPlayerSpawned(id, name, _now).OfType<SendTo>().Single();
        var hello = guest.OnMessage(hi.Msg, _now).OfType<SendToServer>().Single();
        var welcome = host.OnMessage(id, hello.Msg, false, _now).OfType<SendTo>().Single();
        var store = guest.OnMessage(welcome.Msg, _now).OfType<StoreMemberKey>().Single();
        Assert.Equal(ClientPhase.Joined, guest.Phase);
        Assert.Equal(realm, store.WorldId);
        if (key != null) Assert.Equal(key, store.MemberKey);
        return new Peer(id, guest, store.MemberKey);
    }

    private void Deliver(IReadOnlyList<HostCommand> commands, params Peer[] peers)
    {
        var updates = commands.OfType<SendTo>().ToArray();
        Assert.Equal(peers.Select(p => p.Id).OrderBy(i => i), updates.Select(u => u.ConnId).OrderBy(i => i));
        Assert.Single(commands.OfType<UsersChanged>());
        foreach (var peer in peers)
            Assert.Single(peer.Client.OnMessage(updates.Single(u => u.ConnId == peer.Id).Msg, _now).OfType<AccessChanged>());
    }

    private void Expect(HostSession host, Peer peer, string role)
    {
        Assert.Equal(ScheduleAccess.Catalog.RoleName(role), host.Guests.Single(x => x.ConnId == peer.Id).RoleName);
        Assert.Equal(role, peer.Client.RoleId);
        foreach (var f in ScheduleAccess.Catalog.Features)
            Assert.Equal(host.RoleAllows(role, f.Id), peer.Client.Can(f.Id));
    }

    private RequestFinished Ask(HostSession host, Peer peer, IReadOnlyList<ClientCommand> sent, out IReadOnlyList<HostCommand> commands)
    {
        commands = host.OnMessage(peer.Id, sent.OfType<SendToServer>().Single().Msg, false, _now);
        return commands.OfType<SendTo>().Where(x => x.ConnId == peer.Id)
            .SelectMany(x => peer.Client.OnMessage(x.Msg, _now)).OfType<RequestFinished>().Single();
    }

    private void TryEdit(HostSession host, WorldState state, Peer peer, string key, string value, bool permitted)
    {
        var before = state.Get(key)!;
        Assert.NotEqual(before.Value, value);
        var answer = Ask(host, peer, peer.Client.RequestChange(key, value, _now, out _), out var commands);
        Assert.Equal(permitted, answer.Ok);
        Assert.Equal(permitted ? 1 : 0, commands.OfType<StateChanged>().Count());
        Assert.Equal(permitted ? value : before.Value, state.Get(key)!.Value);
        if (!permitted) Assert.Equal("Bunu değiştirme yetkin yok.", answer.Error);
    }

    private void TryBets(HostSession host, WorldState state, Peer peer, int maximum, bool permitted) =>
        TryEdit(host, state, peer, SlotNet.Key, SlotNet.Encode(10, maximum), permitted);

    [Fact]
    public void Player_may_play_but_change_nothing()
    {
        var state = new WorldState();
        var host = Open(state);
        var konuk = Join(host, 1);
        Expect(host, konuk, TestAccess.Player);
        TryBets(host, state, konuk, 500, false);
        TryEdit(host, state, konuk, PlinkoNet.Key, PlinkoNet.EncodeLimits(new PlinkoNet.Limits(1, 5000)), false);
        TryEdit(host, state, konuk, PlinkoNet.OddsKey, "1,0,0,0,0,0,0,0,0,0,0,0,1", false);
        TryEdit(host, state, konuk, PlinkoNet.KioskKey, PlinkoNet.EncodeKiosk(new PlinkoNet.Kiosk(1, 2, 3, 4)), false);
        var drop = Ask(host, konuk, konuk.Client.SendAction(PlinkoNet.ModuleId, PlinkoNet.ActionDrop,
            PlinkoNet.EncodeDrop(10, Guid.NewGuid()), _now, out _), out _);
        Assert.True(drop.Ok, drop.Error);
    }

    [Fact]
    public void Role_holds_in_the_next_session_and_in_another_world()
    {
        var firstState = new WorldState();
        var first = Open(firstState);
        var konuk = Join(first, 1);
        Deliver(first.SetRole(1, TestAccess.Manager), konuk);
        Expect(first, konuk, TestAccess.Manager);
        TryBets(first, firstState, konuk, 500, true);
        Assert.True(_access.TrySave(1, out _));

        var otherState = new WorldState();
        var other = Open(otherState);
        var back = Join(other, 7, konuk.Key);
        Expect(other, back, TestAccess.Manager);
        TryBets(other, otherState, back, 1000, true);
        Assert.Single(other.Users);

        Deliver(other.SetRole(7, TestAccess.Player), back);
        TryBets(other, otherState, back, 2000, false);
    }

    [Fact]
    public void Closing_a_permission_works_at_once_for_everybody_with_that_role()
    {
        var state = new WorldState();
        var host = Open(state);
        var player = Join(host, 1);
        var manager = Join(host, 2);
        Deliver(host.SetRole(2, TestAccess.Manager), manager);

        Deliver(host.SetFeature(TestAccess.Player, PlinkoNet.FeaturePlay, false), player);
        Assert.False(player.Client.Can(PlinkoNet.FeaturePlay));
        Assert.True(manager.Client.Can(PlinkoNet.FeaturePlay));
        var refused = Ask(host, player, player.Client.SendAction(PlinkoNet.ModuleId, PlinkoNet.ActionDrop,
            PlinkoNet.EncodeDrop(10, Guid.NewGuid()), _now, out _), out var commands);
        Assert.False(refused.Ok);
        Assert.Equal("Bunu yapma yetkin yok.", refused.Error);
        Assert.Single(commands); // no result event: no bet is taken

        Deliver(host.SetFeature(TestAccess.Player, PlinkoNet.FeatureEditLimits, true), player);
        TryEdit(host, state, player, PlinkoNet.Key, PlinkoNet.EncodeLimits(new PlinkoNet.Limits(1, 5000)), true);
        TryEdit(host, state, manager, PlinkoNet.Key, PlinkoNet.EncodeLimits(new PlinkoNet.Limits(1, 1000)), false);
        Assert.Empty(host.SetFeature(TestAccess.Player, PlinkoNet.FeatureEditLimits, true));
        Assert.Empty(host.SetFeature(TestAccess.Admin, PlinkoNet.FeaturePlay, false));
        Assert.Empty(host.SetFeature(TestAccess.Player, "nope", true));
    }

    [Fact]
    public void Role_follows_the_key_on_every_connection_but_not_the_connection_number_or_name()
    {
        var state = new WorldState();
        var host = Open(state);
        var first = Join(host, 1);
        var duplicate = Join(host, 2, first.Key);
        Deliver(host.SetRole(1, TestAccess.Manager), first, duplicate);
        host.OnDisconnected(1);
        var different = Join(host, 1);
        Assert.NotEqual(first.Key, different.Key);
        Expect(host, different, TestAccess.Player);
        TryBets(host, state, different, 500, false);
        var rejoined = Join(host, 3, duplicate.Key);
        Expect(host, rejoined, TestAccess.Manager);
        Deliver(host.SetRole(3, TestAccess.Player), duplicate, rejoined);
        TryBets(host, state, rejoined, 500, false);
        TryBets(host, state, duplicate, 500, false);
    }

    [Fact]
    public void Role_can_be_given_while_the_user_is_away_and_admin_never()
    {
        var host = Open(new WorldState());
        var konuk = Join(host, 1, name: "konuk");
        Join(host, 2, name: "Ada");
        string id = host.UserIdOf(1)!;
        Assert.Empty(host.AssignRole(id, TestAccess.Admin));
        Assert.Empty(host.ForgetUser(id)); // still here
        host.OnDisconnected(1);
        Assert.Equal(new[] { "Ada", "konuk" }, host.Users.Select(u => u.Name));
        Assert.Equal(new[] { true, false }, host.Users.Select(u => u.Online));
        Assert.IsType<UsersChanged>(Assert.Single(host.AssignRole(id, TestAccess.Manager)));
        Expect(host, Join(host, 4, konuk.Key, "konuk"), TestAccess.Manager);
        host.OnDisconnected(4);
        Assert.Single(host.ForgetUser(id));
        Assert.Equal("Ada", Assert.Single(host.Users).Name);
    }

    [Fact]
    public void Older_version_is_told_about_the_version_instead_of_losing_the_connection()
    {
        var host = Open(new WorldState());
        host.OnConnected(1, 0);
        var hi = host.OnPlayerSpawned(1, "Test", 0).OfType<SendTo>().Single();
        Assert.Contains("\"WorldId\"", hi.Msg.Body); // what a protocol 1 guest needs to answer
        var hello = new NetMessage(Dir.ToServer, MsgType.Hello, 1, Json.Write(new HelloBody { Protocol = 1, GameVersion = "0.4.7f12" }));
        var reply = host.OnMessage(1, hello, false, 1).OfType<SendTo>().Single();
        Assert.Equal(MsgType.Reject, reply.Msg.Type);
        Assert.Contains("CandyNet sürümü uyuşmuyor", reply.Msg.Body.Replace("\\u00FC", "ü").Replace("\\u015F", "ş"));
        Assert.Empty(host.Users);
    }

    [Fact]
    public void Name_sent_before_the_spawn_gives_way_to_the_spawn_name()
    {
        var host = Open(new WorldState());
        host.OnConnected(1, 0);
        host.OnMessage(1, new NetMessage(Dir.ToServer, MsgType.Hello, 1, Json.Write(new HelloBody
        {
            Protocol = Protocol.Version, GameVersion = "0.4.7f12", Modules = _modules.Versions(), PlayerName = "konuk"
        })), false, 0);
        Assert.IsType<UsersChanged>(Assert.Single(host.OnPlayerSpawned(1, "stranger", 1)));
        Assert.Equal("stranger", Assert.Single(host.Users).Name);
        Assert.Equal("stranger", Assert.Single(host.Guests).Name);
    }

    [Fact]
    public void Malformed_welcome_gives_no_access()
    {
        foreach (string body in new[] { "\"RoleId\":null", "\"RoleName\":null", "\"Features\":null", "\"Features\":[null]" })
        {
            var guest = new ClientSession(new HelloBody(), _ => null, null);
            guest.OnMessage(new NetMessage(Dir.ToClient, MsgType.Welcome, 1,
                "{\"MemberKey\":\"k\",\"WorldId\":\"w\"," + body + "}"), 0);
            Assert.NotEqual(ClientPhase.Joined, guest.Phase);
            Assert.False(guest.Can(PlinkoNet.FeaturePlay));
        }
    }
}
