using System;
using System.Collections.Generic;
using System.Linq;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class SessionFrameTests
{
    [Theory]
    [InlineData(10.00, true)]
    [InlineData(10.05, true)]
    [InlineData(10.05, false)]
    public void Host_checks_for_a_queued_hello_before_expiring_the_guest(double now, bool replied)
    {
        var modules = new ModuleSet(Array.Empty<ModuleSpec>());
        var facts = new ServerFacts(Protocol.Version, "0.4.7f12", modules.Versions(), modules.Names(), null);
        var host = new HostSession(modules, new WorldState(), TestAccess.New("world", () => "member"), facts, TestAccess.Room());
        var guest = new ClientSession(new HelloBody
        {
            Protocol = Protocol.Version, GameVersion = facts.GameVersion, Platform = "Steam", PlayerName = "Ece"
        }, _ => null, null);
        host.OnConnected(1, 0);
        var hi = Assert.Single(host.OnPlayerSpawned(1, "Ece", 0).OfType<SendTo>());
        var hello = Assert.Single(guest.OnMessage(hi.Msg, 0.1).OfType<SendToServer>());
        var queue = new Queue<NetMessage>();
        if (replied) queue.Enqueue(hello.Msg);

        var output = new List<HostCommand>();
        var frame = new SessionFrame();
        frame.Tick(now, _ => { }, t =>
        {
            while (queue.TryDequeue(out var msg))
                output.AddRange(host.OnMessage(1, msg, false, t));
        }, t => output.AddRange(host.Tick(t)));

        Assert.Equal(replied, Assert.Single(host.Guests).Accepted);
        if (replied)
        {
            Assert.Empty(output.OfType<Kick>());
            Assert.Equal(MsgType.Welcome, Assert.Single(output.OfType<SendTo>()).Msg.Type);
        }
        else
        {
            Assert.Equal(1, Assert.Single(output.OfType<Kick>()).ConnId);
            Assert.Empty(host.OnMessage(1, hello.Msg, false, now + 0.1));
        }
    }

    [Fact]
    public void Client_processes_a_queued_result_before_its_request_expires()
    {
        var guest = new ClientSession(new HelloBody(), _ => null, null);
        var welcome = new WelcomeBody { WorldId = "world", MemberKey = "member" };
        guest.OnMessage(new NetMessage(Dir.ToClient, MsgType.Welcome, 1, Json.Write(welcome)), 0);
        guest.SendAction("example", "play", "", 1, out var id);
        var reply = new NetMessage(Dir.ToClient, MsgType.Result, 2, Json.Write(new ResultBody { ReqId = id, Ok = true }));
        var output = new List<ClientCommand>();
        new SessionFrame().Tick(6.1, _ => { },
            t => output.AddRange(guest.OnMessage(reply, t)), t => output.AddRange(guest.Tick(t, 0)));
        Assert.Equal(new RequestFinished(id, true, null), Assert.Single(output.OfType<RequestFinished>()));
    }

    [Fact]
    public void Refresh_precedes_dispatch_and_messages_are_drained_even_between_polls()
    {
        var frame = new SessionFrame();
        var phases = new List<string>();
        foreach (double t in new[] { 0, 0.1, 0.25 })
            frame.Tick(t, _ => phases.Add("refresh"), _ => phases.Add("drain"), _ => phases.Add("deadlines"));
        Assert.Equal(new[] { "refresh", "drain", "deadlines", "drain", "refresh", "drain", "deadlines" }, phases);
    }
}
