using CandyLoader.Access.Application;
using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

/// <summary>The room's goal between the host and its guests.</summary>
public class GuideNetTests
{
    private readonly AccessService _access;
    private readonly RoomService _room = TestAccess.Room();
    private readonly HostSession _host;
    private readonly MemoryGoals _store = new();
    private readonly Dictionary<string, int> _modules;
    private double _now = 1;
    private long _act;
    private int _keys;

    public GuideNetTests()
    {
        _access = TestAccess.New("w1", () => "key-" + ++_keys);
        var modules = new ModuleSet(new[] { SlotNet.Module(SlotNet.Encode(5, 100), () => new[] { 5, 10 }), PlinkoNet.Spec(_ => 0, () => _now) });
        var state = new WorldState();
        modules.SeedDefaults(state);
        _modules = modules.Versions();
        _host = new HostSession(modules, state, _access, new ServerFacts(Protocol.Version, "g", _modules, modules.Names(), null, 0), _room)
            { HostName = "Yaman", Guide = new SharedGoal(_store, "w1", () => GuideSample.Book()) };
    }

    private IReadOnlyList<HostCommand> Join(int conn, string name, string role = "oyuncu", bool old = false)
    {
        _host.OnConnected(conn, _now);
        _host.OnPlayerSpawned(conn, name, _now);
        var cmds = _host.OnMessage(conn, new NetMessage(Dir.ToServer, MsgType.Hello, 1, Json.Write(new HelloBody
        {
            Protocol = Protocol.Version, ModVersion = "1", GameVersion = "g", Platform = "Steam", PlayerName = name, Modules = _modules,
            Supports = old ? new() { RoomNet.Id } : new() { RoomNet.Id, GuideNet.Id },
        })), false, _now);
        Assert.NotNull(_host.UserIdOf(conn));
        if (role != "oyuncu") _host.SetRole(conn, role);
        return cmds;
    }

    private IReadOnlyList<HostCommand> Ask(int conn, string name, string data) => _host.OnMessage(conn, new NetMessage(Dir.ToServer, MsgType.Action, 1,
        Json.Write(new ActionBody { ActId = ++_act, Module = GuideNet.Id, Name = name, Data = data })), false, _now);
    private IReadOnlyList<HostCommand> Set(int conn, string item = "cocaine", int count = 20) => Ask(conn, GuideNet.Set, Json.Write(new GuideRequest { Item = item, Count = count }));

    private static string? Error(IEnumerable<HostCommand> cmds)
    {
        Assert.True(Json.TryRead<ResultBody>(Assert.Single(cmds.OfType<SendTo>(), s => s.Msg.Type == MsgType.Result).Msg.Body, out var r));
        Assert.Equal(r!.Error == null, r.Ok);
        return r.Error;
    }

    /// <summary>Who was told, and what: "conn:count item by", "conn:-" for no goal, 0 for the owner's own phone.</summary>
    private static string[] Told(IEnumerable<HostCommand> cmds) => cmds.Select(c =>
    {
        EventBody? e = c is LocalEvent l ? l.Event : null;
        if (c is SendTo { Msg.Type: MsgType.Event } s) Assert.True(Json.TryRead(s.Msg.Body, out e));
        if (e == null || !GuideNet.ReadGoal(e, out var goal)) return null;
        return (c is SendTo to ? to.ConnId : 0) + ":" + (goal == null ? "-" : $"{goal.Count} {goal.Item} {goal.By}");
    }).Where(x => x != null).Select(x => x!).ToArray();

    [Fact]
    public void A_manager_sets_it_and_everybody_sees_who_did()
    {
        Join(1, "Ada", "yonetici"); Join(2, "Mert"); Join(3, "Eski", old: true);
        var cmds = Set(1);
        Assert.Null(Error(cmds));
        Assert.Equal(new[] { "0:20 cocaine Ada", "1:20 cocaine Ada", "2:20 cocaine Ada" }, Told(cmds));
        Assert.Equal(("Ada", "Ortak hedef: 20 Cocaine"), (_room.Audit[0].By, _room.Audit[0].Text));
        cmds = Ask(1, GuideNet.Clear, "{}");
        Assert.Null(Error(cmds));
        Assert.Equal(new[] { "0:-", "1:-", "2:-" }, Told(cmds));
        Assert.Equal("Ortak hedef kaldırıldı", _room.Audit[0].Text);
        Assert.Empty(Told(Ask(1, GuideNet.Clear, "{}")));
    }

    [Fact]
    public void A_player_is_refused_whatever_the_button_shows()
    {
        Join(2, "Mert");
        Assert.Equal(RoomNet.NotAllowed, Error(Set(2)));
        Assert.Equal(RoomNet.NotAllowed, Error(Ask(2, GuideNet.Clear, "{}")));
        Assert.Null(_host.Guide!.Current);
        _host.SetFeature("oyuncu", ScheduleAccess.GuideGoal, true);
        Assert.Null(Error(Set(2)));
        _host.SetFeature("oyuncu", ScheduleAccess.GuideView, false);
        Assert.Equal(RoomNet.NotAllowed, Error(Set(2, "meth")));
        Assert.Equal("cocaine", _host.Guide.Current!.Item);
    }

    [Fact]
    public void Nonsense_is_refused()
    {
        Join(1, "Ada", "yonetici");
        Assert.Equal(SharedGoal.NoProduct, Error(Set(1, "cocaleaf")));
        Assert.Equal(SharedGoal.BadCount, Error(Set(1, "cocaine", 1000)));
        Assert.Equal(RoomNet.BadRequest, Error(Ask(1, GuideNet.Set, "broken")));
        Assert.Equal("Bilinmeyen işlem.", Error(Ask(1, "give", "{}")));
        Assert.Null(_host.Guide!.Current);
    }

    [Fact]
    public void Five_in_ten_seconds_is_the_most()
    {
        Join(1, "Ada", "yonetici");
        for (int i = 1; i <= 5; i++) Assert.Null(Error(Set(1, "cocaine", i)));
        Assert.Equal(RoomNet.TooFast, Error(Set(1, "cocaine", 6)));
        _now += 10;
        Assert.Null(Error(Set(1, "cocaine", 7)));
    }

    [Fact]
    public void Newcomers_and_those_who_get_the_right_back_are_told()
    {
        Assert.DoesNotContain(Told(Join(1, "Ada")), t => t.StartsWith('1'));
        _host.GuideByHost(GuideNet.Set, new GuideRequest { Item = "meth", Count = 10 }, out var error);
        Assert.Null(error);
        var cmds = Join(2, "Mert").ToList();
        Assert.Equal(new[] { "2:10 meth Yaman" }, Told(cmds));
        Assert.True(cmds.FindIndex(c => c is SendTo { Msg.Type: MsgType.Welcome }) < cmds.FindIndex(c => c is SendTo { Msg.Type: MsgType.Event }));
        Assert.Empty(Told(Join(3, "Eski", old: true)));
        Assert.Empty(Told(_host.SetFeature("oyuncu", ScheduleAccess.GuideView, false)));
        Assert.Empty(Told(Join(4, "Can")));
        Assert.Equal(new[] { "0:5 meth Yaman" }, Told(_host.GuideByHost(GuideNet.Set, new GuideRequest { Item = "meth", Count = 5 }, out _)));
        Assert.Equal(new[] { "1:5 meth Yaman", "2:5 meth Yaman", "4:5 meth Yaman" }, Told(_host.SetFeature("oyuncu", ScheduleAccess.GuideView, true)));
    }

    [Fact]
    public void The_goal_is_there_again_after_a_restart()
    {
        _host.GuideByHost(GuideNet.Set, new GuideRequest { Item = "meth", Count = 10 }, out _);
        Assert.Equal(new Goal("meth", 10, By: "Yaman"), new SharedGoal(_store, "w1", () => null).Current);
    }

    [Theory]
    [InlineData("room", "goal", """{"Item":"meth","Count":5,"By":"x"}""")]
    [InlineData("guide", "other", """{"Item":"meth","Count":5,"By":"x"}""")]
    [InlineData("guide", "goal", "broken")] [InlineData("guide", "goal", "null")]
    [InlineData("guide", "goal", """{"Item":"meth","Count":0}""")] [InlineData("guide", "goal", """{"Item":"meth","Count":5000}""")]
    public void A_guest_ignores_a_malformed_goal(string module, string name, string data) =>
        Assert.False(GuideNet.ReadGoal(new EventBody { Module = module, Name = name, Data = data }, out _));

    [Fact]
    public void Host_texts_are_cleaned()
    {
        Assert.True(GuideNet.ReadGoal(new EventBody { Module = "guide", Name = "goal", Data = Json.Write(new GoalBody { Item = "meth", Count = 5, By = "A\nda" + new string('x', 500) }) }, out var goal));
        Assert.True(goal!.By.Length <= 64 && !goal.By.Contains('\n'));
        Assert.True(GuideNet.ReadGoal(new EventBody { Module = "guide", Name = "goal", Data = """{"Item":null,"Count":0,"By":null}""" }, out goal));
        Assert.Null(goal);
    }
}
