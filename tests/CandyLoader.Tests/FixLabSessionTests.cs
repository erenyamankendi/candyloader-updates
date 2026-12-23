using CandyLoader.Access.Application;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

/// <summary>Run both peers in memory with the shipping module definitions and chunk format.</summary>
public class FixLabSessionTests
{
    private double _clock;
    private readonly ModuleSet _modules;
    private readonly ServerFacts _server;
    private readonly WorldState _state = new();
    private readonly AccessService _members;
    private readonly HostSession _host;
    private readonly ChunkAssembler _receiver = new();

    public FixLabSessionTests()
    {
        int bit = 0;
        _modules = new ModuleSet(new[] {
            SlotNet.Module(SlotNet.EncodeList(new[] { 5, 10, 25, 50, 100 }), () => null),
            PlinkoNet.Spec(_ => bit++ < 12 ? 0 : bit % 2, () => _clock)
        });
        _modules.SeedDefaults(_state);
        _server = new ServerFacts(Protocol.Version, "0.4.7f12", _modules.Versions(), _modules.Names(), null, 4);
        int key = 0;
        _members = TestAccess.New("world", () => "session-test-" + ++key);
        _host = new HostSession(_modules, _state, _members, _server, TestAccess.Room());
    }

    private NetMessage Transfer(NetMessage original)
    {
        var parts = Envelope.Encode(original, 37);
        var output = parts.Reverse().Select(p => _receiver.Accept(original.Dir.ToString(), p, _clock))
            .OfType<NetMessage>().ToList();
        Assert.Equal(original, Assert.Single(output));
        return output[0];
    }

    private ClientSession Join(int id, string? savedKey = null)
    {
        var client = new ClientSession(new HelloBody
        {
            Protocol = Protocol.Version, GameVersion = _server.GameVersion, Platform = "Steam",
            Modules = _modules.Versions(), ModVersion = "0.1.1-fixlab.6", PlayerName = "Test"
        }, _ => savedKey, null);
        _host.OnConnected(id, _clock);
        client.OnLocalPlayerSpawned(_clock);
        var hi = _host.OnPlayerSpawned(id, "Test", _clock).OfType<SendTo>().Single();
        var hello = client.OnMessage(Transfer(hi.Msg), _clock).OfType<SendToServer>().Single();
        var answer = _host.OnMessage(id, Transfer(hello.Msg), false, _clock).OfType<SendTo>().Single();
        client.OnMessage(Transfer(answer.Msg), _clock);
        Assert.Equal(ClientPhase.Joined, client.Phase);
        return client;
    }

    [Theory]
    [InlineData(1, "0.1.0")]
    [InlineData(2, "0.1.1-fixlab.4")]
    [InlineData(3, "0.1.1-fixlab.5")]
    public void Older_client_is_refused_before_receiving_world_settings(int version, string mod)
    {
        var versions = _modules.Versions();
        Assert.Equal(4, versions[PlinkoNet.ModuleId]);
        versions[PlinkoNet.ModuleId] = version;
        var guest = new ClientSession(new HelloBody
        {
            Protocol = Protocol.Version, GameVersion = _server.GameVersion, Platform = "Steam",
            Modules = versions, ModVersion = mod, PlayerName = "Test"
        }, _ => null, null);
        _host.OnConnected(1, _clock);
        guest.OnLocalPlayerSpawned(_clock);
        var hi = _host.OnPlayerSpawned(1, "Test", _clock).OfType<SendTo>().Single();
        var hello = guest.OnMessage(Transfer(hi.Msg), _clock).OfType<SendToServer>().Single();
        var reply = _host.OnMessage(1, Transfer(hello.Msg), false, _clock).OfType<SendTo>().Single();
        guest.OnMessage(Transfer(reply.Msg), _clock);
        Assert.Equal(ClientPhase.Rejected, guest.Phase);
        Assert.Null(guest.StateValue(PlinkoNet.Key));
        Assert.Empty(_members.Users);
    }

    [Fact]
    public void Owner_weights_reach_current_and_new_players_and_even_manager_cannot_overwrite()
    {
        var player = Join(1);
        var encoded = "5,0,0,0,0,0,0,0,0,0,0,0,1";
        var apply = _host.SetByHost(PlinkoNet.OddsKey, encoded).OfType<SendTo>().Single();
        player.OnMessage(Transfer(apply.Msg), _clock);
        Assert.Equal(encoded, player.StateValue(PlinkoNet.OddsKey));
        var promote = _host.SetRole(1, TestAccess.Manager).OfType<SendTo>().Single();
        player.OnMessage(Transfer(promote.Msg), _clock);
        var request = player.RequestChange(PlinkoNet.OddsKey, PlinkoOdds.Default.Encode(), _clock, out var id)
            .OfType<SendToServer>().Single();
        var reply = _host.OnMessage(1, Transfer(request.Msg), false, _clock).OfType<SendTo>().Single();
        var outcome = player.OnMessage(Transfer(reply.Msg), _clock).OfType<RequestFinished>().Single();
        Assert.Equal(id, outcome.ReqId);
        Assert.False(outcome.Ok);
        Assert.Equal(encoded, _state.Get(PlinkoNet.OddsKey)?.Value);
        Assert.Equal(encoded, Join(2).StateValue(PlinkoNet.OddsKey));
        // Older worlds get natural weights, and re-seeding an edited world preserves the owner's values.
        var old = new WorldState();
        old.Set(PlinkoNet.Key, PlinkoNet.EncodeLimits(new PlinkoNet.Limits(50, 500)));
        _modules.SeedDefaults(old);
        Assert.Equal(PlinkoOdds.Default.Encode(), old.Get(PlinkoNet.OddsKey)?.Value);
        Assert.Equal(new PlinkoNet.Limits(50, 500), PlinkoNet.LimitsOrDefault(old.Get(PlinkoNet.Key)?.Value));
        Assert.True(WorldFile.TryDeserialize(WorldFile.Serialize(_state, new MemberRegistry()), out var restored, out _));
        _modules.SeedDefaults(restored);
        Assert.Equal(encoded, restored.Get(PlinkoNet.OddsKey)?.Value);
    }

    [Fact]
    public void Joining_then_rejoining_keeps_world_settings_and_role()
    {
        var player = Join(1);
        var bets = SlotNet.Encode(100, 500000);
        var apply = _host.SetByHost(SlotNet.Key, bets).OfType<SendTo>().Single();
        player.OnMessage(Transfer(apply.Msg), _clock);
        Assert.Equal(bets, player.StateValue(SlotNet.Key));
        var role = _host.SetRole(1, TestAccess.Manager).OfType<SendTo>().Single();
        player.OnMessage(Transfer(role.Msg), _clock);
        Assert.Equal(TestAccess.Manager, player.RoleId);
        string key = Assert.Single(_members.Users).Key;
        _host.OnDisconnected(1);
        _clock += 1;
        var again = Join(2, key);
        Assert.Equal(bets, again.StateValue(SlotNet.Key));
        Assert.Equal(TestAccess.Manager, again.RoleId);
        Assert.Single(_members.Users);
    }

    [Fact]
    public void Ten_balls_round_trip_through_one_chunked_decision_and_settle_once()
    {
        var player = Join(1);
        var batch = new PlinkoRound();
        Assert.True(batch.TryStart(100, _clock, 10));
        var data = PlinkoNet.EncodeDrop(100, batch.RoundId, 10);
        var action = player.SendAction(PlinkoNet.ModuleId, PlinkoNet.ActionDrop, data, _clock, out _)
            .OfType<SendToServer>().Single();
        var replies = _host.OnMessage(1, Transfer(action.Msg), false, _clock).OfType<SendTo>().ToArray();
        var evt = replies.SelectMany(m => player.OnMessage(Transfer(m.Msg), _clock))
            .OfType<EventReceived>().Single().Event;
        Assert.True(PlinkoNet.TryDecodeResult(evt.Data, out var result));
        Assert.Equal(10, result!.Count);
        Assert.Equal(0, result.SlotAt(0));
        Assert.All(Enumerable.Range(1, 9), i => Assert.Equal(6, result.SlotAt(i)));
        Assert.Equal(2450, result.TotalWin);
        var ledger = new List<int>();
        bool Post(int delta) { ledger.Add(delta); return true; }
        Assert.Equal(PlinkoRound.Settlement.Applied, batch.Settle(result, .1, 1000, Post));
        Assert.Equal(PlinkoRound.Settlement.Ignored, batch.Settle(result, .2, 1000, Post));
        Assert.Equal(1450, Assert.Single(ledger));
    }

    [Fact]
    public void Expired_drop_at_the_same_stake_is_ignored_and_only_real_result_posts()
    {
        var player = Join(1);
        var ball = new PlinkoRound();
        var ledger = new List<int>();
        bool Post(int delta) { ledger.Add(delta); return true; }

        NetMessage[] Drop(double now, out long id)
        {
            _clock = now;
            Assert.True(ball.TryStart(100, now));
            var data = PlinkoNet.EncodeDrop(100, ball.RoundId);
            var action = player.SendAction(PlinkoNet.ModuleId, PlinkoNet.ActionDrop, data, now, out id)
                .OfType<SendToServer>().Single();
            return _host.OnMessage(1, Transfer(action.Msg), false, now).OfType<SendTo>().Select(x => x.Msg).ToArray();
        }
        PlinkoNet.Result Deliver(NetMessage[] packets)
        {
            var evt = packets.SelectMany(m => player.OnMessage(Transfer(m), _clock))
                .OfType<EventReceived>().Single().Event;
            Assert.True(PlinkoNet.TryDecodeResult(evt.Data, out var result));
            return result!;
        }

        var first = Drop(1, out var a);
        var expired = player.Tick(6.01, 25).OfType<RequestFinished>().Single();
        Assert.Equal(a, expired.ReqId);
        Assert.False(expired.Ok);
        Assert.True(ball.Cancel());
        var second = Drop(6.2, out var b);
        Assert.NotEqual(a, b);
        _clock = 6.3;
        var stale = Deliver(first);
        Assert.Equal(2000, stale.Win);
        Assert.Equal(PlinkoRound.Settlement.Ignored, ball.Settle(stale, _clock, 100, Post));
        Assert.Empty(ledger);
        _clock = 6.4;
        var correct = Deliver(second);
        Assert.Equal(50, correct.Win);
        Assert.Equal(PlinkoRound.Settlement.Applied, ball.Settle(correct, _clock, 100, Post));
        Assert.True(ball.TryLand(_clock, true, out int win));
        Assert.Equal(50, win);
        Assert.Equal(-50, Assert.Single(ledger));
    }
}
