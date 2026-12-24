#nullable enable
using System;
using System.Collections.Generic;

namespace CandyLoader.Logic.Net;

/// <summary>Something the game layer must do for the guest session, in list order.</summary>
public abstract record ClientCommand;

/// <summary>Send one message to the host.</summary>
public sealed record SendToServer(NetMessage Msg) : ClientCommand;

/// <summary>A newer state entry arrived: apply it to the game. Only emitted for strictly newer revisions.</summary>
public sealed record ApplyState(StateEntry Entry) : ClientCommand;

/// <summary>A Turkish line for the guest's screen.</summary>
public sealed record ShowStatus(string Text) : ClientCommand;

/// <summary>The host has no CandyLoader: switch every modded feature off.</summary>
public sealed record ResetToVanilla() : ClientCommand;

/// <summary>Remember the key this host issued for this world (it is never logged).</summary>
public sealed record StoreMemberKey(string WorldId, string MemberKey) : ClientCommand;

/// <summary>A request or action ended: answered by the host, or timed out.</summary>
public sealed record RequestFinished(long ReqId, bool Ok, string? Error) : ClientCommand;

/// <summary>The host turned this guest away and ends the connection in two seconds. Reason is the host's text.</summary>
public sealed record Refused(string Reason) : ClientCommand;

public sealed record EventReceived(EventBody Event) : ClientCommand;

/// <summary>The host changed this guest's role or what the role may do. RoleName is the host's text.</summary>
public sealed record AccessChanged(string RoleName, bool NewRole) : ClientCommand;

public enum ClientPhase { Idle, WaitingForHi, Joined, VanillaHost, Rejected }

/// <summary>
/// The guest's CandyNet state machine. The game layer feeds it decoded host messages, the local player's spawn
/// and clock ticks, and runs the commands it returns. It never touches the game or a clock.
/// Host input is not trusted to be well formed: anything malformed or out of turn is ignored. Not thread-safe.
/// </summary>
public sealed class ClientSession
{
    private const double HiTimeout = 10;
    private const double AnswerTimeout = 5;
    private const double PingInterval = 5;
    private const string NoAnswer = "Cevap gelmedi.";
    private const string NotConnected = "Sunucuya bağlı değilsin.";

    private static readonly ClientCommand[] None = Array.Empty<ClientCommand>();

    private readonly HelloBody _template;
    private readonly Func<string, string?> _memberKeyForWorld;
    private readonly string? _invitePassword;
    private readonly ClientStateView _view = new();
    private readonly Dictionary<long, double> _pending = new(); // request or action id -> deadline
    private double _spawnedAt;
    private double _nextPing;
    private long _nextId = 1; // requests and actions share it: the host answers both with ResultBody.ReqId
    private long _seq;

    public ClientSession(HelloBody helloTemplate, Func<string, string?> memberKeyForWorld, string? invitePassword)
    {
        _template = helloTemplate;
        _memberKeyForWorld = memberKeyForWorld;
        _invitePassword = invitePassword;
    }

    public ClientPhase Phase { get; private set; } = ClientPhase.Idle;
    public string RoleId { get; private set; } = "";
    /// <summary>The host's text: clean it before showing it.</summary>
    public string RoleName { get; private set; } = "";
    private HashSet<string> _features = new(StringComparer.Ordinal);

    /// <summary>What the host lets this guest do. Only for screens; the host decides again on every message.</summary>
    public bool Can(string feature) => Phase == ClientPhase.Joined && _features.Contains(feature);

    public string? WorldId { get; private set; }

    public string? StateValue(string key) => _view.Value(key);

    /// <summary>Starts the 10 s wait for Hi. Only the first spawn (phase Idle) does anything.</summary>
    public IReadOnlyList<ClientCommand> OnLocalPlayerSpawned(double now)
    {
        if (Phase != ClientPhase.Idle) return None;
        Phase = ClientPhase.WaitingForHi;
        _spawnedAt = now;
        return None;
    }

    public IReadOnlyList<ClientCommand> OnMessage(NetMessage msg, double now)
    {
        if (msg == null || msg.Dir != Dir.ToClient) return None;
        switch (msg.Type)
        {
            case MsgType.Hi: return OnHi(msg.Body);
            case MsgType.Welcome: return OnWelcome(msg.Body, now);
            case MsgType.Reject: return OnReject(msg.Body);
            case MsgType.State: return OnState(msg.Body);
            case MsgType.Result: return OnResult(msg.Body);
            case MsgType.Event: return OnEvent(msg.Body);
            default: return None;
        }
    }

    public IReadOnlyList<ClientCommand> RequestChange(string key, string value, double now, out long reqId)
    {
        reqId = _nextId++;
        if (Phase != ClientPhase.Joined) return Finished(reqId, NotConnected);
        _pending[reqId] = now + AnswerTimeout;
        return One(Send(MsgType.Request, new RequestBody { ReqId = reqId, Key = key, Value = value }));
    }

    public IReadOnlyList<ClientCommand> SendAction(string module, string name, string data, double now, out long actId)
    {
        actId = _nextId++;
        if (Phase != ClientPhase.Joined) return Finished(actId, NotConnected);
        _pending[actId] = now + AnswerTimeout;
        return One(Send(MsgType.Action, new ActionBody { ActId = actId, Module = module, Name = name, Data = data }));
    }

    public IReadOnlyList<ClientCommand> Tick(double now, int rttMs)
    {
        var o = new List<ClientCommand>();
        if (Phase == ClientPhase.WaitingForHi && now - _spawnedAt >= HiTimeout)
        {
            Phase = ClientPhase.VanillaHost;
            o.Add(new ResetToVanilla());
            o.Add(new ShowStatus("Bu sunucuda CandyLoader yok; modlu özellikler bu oyunda kapalı."));
        }

        if (_pending.Count > 0)
        {
            List<long>? expired = null;
            foreach (var p in _pending)
                if (now >= p.Value) (expired ??= new List<long>()).Add(p.Key);
            if (expired != null)
            {
                expired.Sort();
                foreach (var id in expired)
                {
                    _pending.Remove(id);
                    o.Add(new RequestFinished(id, false, NoAnswer));
                }
            }
        }

        if (Phase == ClientPhase.Joined && now >= _nextPing)
        {
            _nextPing = now + PingInterval;
            o.Add(Send(MsgType.Ping, new PingBody { RttMs = Math.Max(0, rttMs) }));
        }
        return o;
    }

    private IReadOnlyList<ClientCommand> OnHi(string body)
    {
        // A late Hi from a slow host still joins; once joined or rejected there is nothing to answer.
        if (Phase == ClientPhase.Joined || Phase == ClientPhase.Rejected) return None;
        if (!Json.TryRead<HiBody>(body, out var hi) || hi == null || string.IsNullOrEmpty(hi.WorldId)) return None;
        var hello = new HelloBody
        {
            Protocol = _template.Protocol,
            ModVersion = _template.ModVersion ?? "",
            GameVersion = _template.GameVersion ?? "",
            Platform = _template.Platform ?? "",
            PlayerCode = _template.PlayerCode ?? "",
            PlayerName = _template.PlayerName ?? "",
            Modules = _template.Modules != null ? new Dictionary<string, int>(_template.Modules) : new Dictionary<string, int>(),
            MemberKey = _memberKeyForWorld(hi.WorldId),
            InvitePassword = _invitePassword,
            Supports = new List<string> { RoomNet.Id, GuideNet.Id },
        };
        return One(Send(MsgType.Hello, hello));
    }

    private IReadOnlyList<ClientCommand> OnWelcome(string body, double now)
    {
        if (Phase == ClientPhase.Rejected) return None;
        if (!Json.TryRead<WelcomeBody>(body, out var w) || w == null || w.Snapshot == null ||
            w.RoleId == null || w.RoleName == null || w.Features == null || w.Features.Contains(null!) ||
            string.IsNullOrEmpty(w.MemberKey) || string.IsNullOrEmpty(w.WorldId)) return None;
        foreach (var e in w.Snapshot)
            if (e == null || e.Key == null || e.Value == null) return None;

        var o = new List<ClientCommand>();
        bool first = Phase != ClientPhase.Joined;
        bool newRole = RoleId != w.RoleId;
        bool newAccess = newRole || !_features.SetEquals(w.Features);
        RoleId = w.RoleId;
        RoleName = w.RoleName;
        _features = new HashSet<string>(w.Features, StringComparer.Ordinal);
        if (first)
        {
            Phase = ClientPhase.Joined;
            WorldId = w.WorldId;
            _nextPing = now + PingInterval;
            o.Add(new StoreMemberKey(w.WorldId, w.MemberKey));
        }
        else if (newAccess)
        {
            o.Add(new AccessChanged(w.RoleName, newRole));
        }
        foreach (var e in w.Snapshot)
            if (_view.Apply(e)) o.Add(new ApplyState(e));
        if (first) o.Add(new ShowStatus("Sunucuya bağlandın."));
        return o;
    }

    private IReadOnlyList<ClientCommand> OnReject(string body)
    {
        if (Phase == ClientPhase.Joined || Phase == ClientPhase.Rejected) return None;
        if (!Json.TryRead<RejectBody>(body, out var r) || r == null || string.IsNullOrEmpty(r.Reason)) return None;
        Phase = ClientPhase.Rejected;
        return new ClientCommand[] { new ShowStatus(r.Reason), new Refused(r.Reason) };
    }

    private IReadOnlyList<ClientCommand> OnState(string body)
    {
        if (Phase != ClientPhase.Joined) return None;
        if (!Json.TryRead<StateEntry>(body, out var e) || e == null || e.Key == null || e.Value == null) return None;
        return _view.Apply(e) ? One(new ApplyState(e)) : None;
    }

    private IReadOnlyList<ClientCommand> OnEvent(string body)
    {
        if (Phase != ClientPhase.Joined) return None;
        if (!Json.TryRead<EventBody>(body, out var e) || e == null ||
            e.Module == null || e.Name == null || e.Data == null) return None;
        return One(new EventReceived(e));
    }

    private IReadOnlyList<ClientCommand> OnResult(string body)
    {
        if (Phase != ClientPhase.Joined) return None;
        if (!Json.TryRead<ResultBody>(body, out var r) || r == null) return None;
        if (!_pending.Remove(r.ReqId)) return None;
        return One(new RequestFinished(r.ReqId, r.Ok, r.Ok ? null : r.Error));
    }

    private static IReadOnlyList<ClientCommand> Finished(long id, string error) =>
        One(new RequestFinished(id, false, error));

    private SendToServer Send<T>(MsgType type, T body) =>
        new(new NetMessage(Dir.ToServer, type, ++_seq, Json.Write(body)));

    private static ClientCommand[] One(ClientCommand c) => new[] { c };
}
