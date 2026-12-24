#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CandyLoader.Access.Application;
using CandyLoader.Access.Domain;

namespace CandyLoader.Logic.Net;

/// <summary>Something the game layer must do for the host session, in list order.</summary>
public abstract record HostCommand;

/// <summary>Send one message to one guest connection.</summary>
public sealed record SendTo(int ConnId, NetMessage Msg) : HostCommand;

public sealed record Kick(int ConnId, string Reason) : HostCommand;

/// <summary>A Turkish line for the host's log and panel. Never carries member keys or passwords.</summary>
public sealed record LogLine(string Text) : HostCommand;

/// <summary>A state value changed: apply it on the host and save the world file.</summary>
public sealed record StateChanged(StateEntry Entry) : HostCommand;

/// <summary>The users or the role-feature table changed: save them.</summary>
public sealed record UsersChanged() : HostCommand;

/// <summary>An action event for the host's own player.</summary>
public sealed record LocalEvent(EventBody Event) : HostCommand;

/// <summary>
/// Too many IP-gate connections ended without a valid password (GateAttempts): close the gate as the panel's button
/// does and post GateAttempts.ClosedNote.
/// </summary>
public sealed record CloseGate() : HostCommand;

/// <summary>Somebody was banned: if the gate is open, its password changes, so that an old invite code opens nothing.</summary>
public sealed record RenewInvite() : HostCommand;

/// <summary>Serial: never used twice, unlike the connection number.</summary>
public sealed record GuestInfo(int ConnId, string Name, string Platform, string ModVersion, string RoleName, int RttMs, bool Accepted,
    long Serial = 0);

/// <summary>One known user for the admin's screen. Id is public; the user's key never gets here.</summary>
public sealed record UserInfo(string Id, string Name, string RoleId, bool Online);

/// <summary>
/// The host's CandyNet state machine. The game layer feeds it connections, player spawns, decoded messages and
/// clock ticks, and runs the commands it returns. It never touches the game and never reads a clock.
/// Peer input is untrusted: anything malformed or out of turn is ignored. Not thread-safe.
/// </summary>
public sealed partial class HostSession
{
    private const double HelloTimeout = 10;
    private const double SpawnTimeout = 120;
    private const double KickDelayAfterReject = 2;
    private const string ServerError = "Sunucuda hata oluştu.";
    private const string PlaceholderName = "Player"; // the spawn name of a guest the host has no platform name for

    private sealed class Guest
    {
        public Guest(int id, double connectedAt, bool viaIpGate, string? account)
        {
            Id = id;
            ConnectedAt = connectedAt;
            ViaIpGate = viaIpGate;
            Account = account;
        }

        public readonly int Id;
        public long Serial;
        public readonly double ConnectedAt;
        public string? Account;          // proven by the transport; never shown, logged or sent
        public string? VisitorId;        // whose time is being counted
        public bool SeesRoom;            // its version shows warnings and notices
        public bool SeesGuide;           // its version has the guide
        public bool ViaIpGate;        // came through the IP gate (at connect, or as its Hello was judged)
        public double? SpawnedAt;     // player spawn; also when Hi was sent, unless already accepted
        public string Name = "";      // from the spawn
        public string HelloName = ""; // from the Hello; stands in for an empty or placeholder spawn name
        public string Platform = "";
        public string ModVersion = "";
        public string? MemberKey;     // set on acceptance
        public int RttMs;
        public double? KickAt;        // set by a Reject
        public string KickReason = "";
        public bool Kicked;

        public bool Accepted => MemberKey != null;
        /// <summary>Rejected or kicked: on its way out, takes no more input.</summary>
        public bool Closing => Kicked || KickAt != null;
        public bool Live => Accepted && !Kicked;

        /// <summary>
        /// The spawn name, unless it is empty or the game's placeholder "Player" (an IP guest has no platform name on
        /// the host) and the Hello gave a name.
        /// </summary>
        public string DisplayName =>
            (Name.Length == 0 || Name == PlaceholderName) && HelloName.Length > 0 ? HelloName : Name;
    }

    private static readonly HostCommand[] None = Array.Empty<HostCommand>();

    private readonly ModuleSet _modules;
    private readonly WorldState _state;
    private readonly AccessService _access;
    private readonly RoomService _room;
    private readonly List<Guest> _guests = new(); // connection order
    private readonly GateAttempts _attempts = new();
    private ServerFacts _facts;
    private long _seq, _serials;

    public HostSession(ModuleSet modules, WorldState state, AccessService access, ServerFacts facts, RoomService room)
    {
        _modules = modules;
        _state = state;
        _access = access;
        _facts = facts;
        _room = room;
    }

    /// <summary>Every known connection, accepted or pending, in connection order.</summary>
    public IReadOnlyList<GuestInfo> Guests
    {
        get
        {
            var list = new List<GuestInfo>(_guests.Count);
            foreach (var g in _guests)
                list.Add(new GuestInfo(g.Id, g.DisplayName, g.Platform, g.ModVersion, _access.RoleOf(g.MemberKey).Name, g.RttMs, g.Accepted, g.Serial));
            return list;
        }
    }

    /// <summary>Everybody this host knows, whoever is here now first, then by name.</summary>
    public IReadOnlyList<UserInfo> Users
    {
        get
        {
            var list = new List<UserInfo>();
            foreach (var u in _access.Users)
                list.Add(new UserInfo(u.Id, u.Name, _access.RoleOf(u).Id, _guests.Exists(g => IsHere(g) && g.MemberKey == u.Key)));
            list.Sort((a, b) => a.Online != b.Online ? (a.Online ? -1 : 1)
                : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) is var byName && byName != 0 ? byName
                : string.CompareOrdinal(a.Id, b.Id));
            return list;
        }
    }

    public bool RoleAllows(string roleId, string featureId) => _access.RoleAllows(roleId, featureId);

    /// <summary>The user behind an accepted connection, or null.</summary>
    public string? UserIdOf(int connId)
    {
        var key = Find(connId)?.MemberKey;
        if (key == null) return null;
        return IdOfKey(key);
    }

    private string? IdOfKey(string? key)
    {
        foreach (var u in _access.Users)
            if (u.Key == key) return u.Id;
        return null;
    }

    /// <summary>
    /// Used when the IP gate password changes (null while the gate is closed). The gate is open exactly while the facts
    /// carry a password, so a password after none means the gate was opened again: the unauthenticated endings
    /// counted so far no longer count. A new password for the open gate ("Kodu yenile") keeps the count.
    /// </summary>
    public void UpdateFacts(ServerFacts facts)
    {
        if (_facts.InvitePassword == null && facts.InvitePassword != null) _attempts.Reset();
        _facts = facts;
    }

    /// <summary>
    /// A repeated connect of a live id is ignored. An id whose entry was kicked or rejected is a reused id
    /// (its disconnect was missed), so the stale entry is replaced by a fresh connection. viaIpGate: the connection
    /// came through the IP gate, so ending without a valid password counts towards closing it (GateAttempts).
    /// account: who the transport itself says this is, or null.
    /// </summary>
    public IReadOnlyList<HostCommand> OnConnected(int connId, double now, bool viaIpGate = false, string? account = null)
    {
        var old = Find(connId);
        if (old != null)
        {
            if (!old.Closing) return None;
            Left(old);
            _guests.Remove(old);
        }
        _guests.Add(new Guest(connId, now, viaIpGate, account) { Serial = ++_serials });
        return None;
    }

    /// <summary>
    /// Sends Hi and starts the Hello clock. A guest already accepted needs no Hi. account: as at the connect, asked
    /// again because the transport may not have known it then.
    /// </summary>
    public IReadOnlyList<HostCommand> OnPlayerSpawned(int connId, string playerName, double now, string? account = null)
    {
        var g = Find(connId);
        if (g == null || g.SpawnedAt != null || g.Closing) return None;
        g.SpawnedAt = now;
        g.Name = playerName ?? "";
        bool identified = g.Account == null && account != null;
        g.Account ??= account;
        if (g.Accepted)
        {
            if (identified)
            {
                _room.Identify(g.VisitorId!, account!);
                if (_room.BanOf(null, account) is { } found)
                {
                    var away = new List<HostCommand>();
                    SeeOff(away, g, now, "Yasaklısın", BanText(found), "Yasaklı.");
                    return away;
                }
            }
            // Its Hello came first, with a name of its own choosing. Every screen shows the spawn name from here on.
            return _access.Rename(g.MemberKey!, g.DisplayName) ? One(new UsersChanged()) : None;
        }
        if (_room.BanOf(null, g.Account) is { } ban)
        {
            var refused = new List<HostCommand>();
            Refuse(refused, g, BanText(ban), now);
            return refused;
        }
        return One(Send(g.Id, MsgType.Hi, new HiBody { Protocol = Protocol.Version, WorldId = _access.RealmId }));
    }

    public IReadOnlyList<HostCommand> OnMessage(int connId, NetMessage msg, bool viaIpGate, double now)
    {
        if (msg == null || msg.Dir != Dir.ToServer) return None;
        var g = Find(connId);
        if (g == null || g.Closing) return None;
        if (msg.Type == MsgType.Hello) return g.Accepted ? None : OnHello(g, msg.Body, viaIpGate, now);
        if (!g.Accepted) return None;
        switch (msg.Type)
        {
            case MsgType.Request: return OnRequest(g, msg.Body);
            case MsgType.Action: return OnAction(g, msg.Body, now);
            case MsgType.Ping:
                if (Json.TryRead<PingBody>(msg.Body, out var ping) && ping != null) g.RttMs = Math.Max(0, ping.RttMs);
                return None;
            default:
                return None;
        }
    }

    public IReadOnlyList<HostCommand> OnDisconnected(int connId)
    {
        var g = Find(connId);
        if (g == null) return None;
        Left(g);
        _guests.Remove(g);
        return g.Accepted ? One(new LogLine($"{g.DisplayName} ayrıldı.")) : None;
    }

    /// <summary>
    /// Kicks that are due. A modless kick and the 120 s no-spawn kick of a guest without a valid password are
    /// unauthenticated endings (CountEnding); a reject's own kick was counted at the reject, if at all.
    /// </summary>
    public IReadOnlyList<HostCommand> Tick(double now)
    {
        var o = new List<HostCommand>();
        foreach (var g in _guests)
        {
            if (g.Kicked) continue;
            if (g.KickAt is double kickAt)
            {
                if (now >= kickAt) KickNow(o, g, g.KickReason);
            }
            else if (g.SpawnedAt is double spawnedAt)
            {
                if (!g.Accepted && now - spawnedAt >= HelloTimeout)
                {
                    KickNow(o, g, $"{g.DisplayName} modsuz olduğu için çıkarıldı.", log: true);
                    CountEnding(o, g, now);
                }
            }
            else if (now - g.ConnectedAt >= SpawnTimeout)
            {
                KickNow(o, g, FormattableString.Invariant($"{g.Id} numaralı bağlantı 120 saniyede oyuna girmedi, çıkarıldı."), log: true);
                if (!g.Accepted) CountEnding(o, g, now);
            }
        }
        TickRoom(o, now);
        return o;
    }

    /// <summary>The host's own change: validated like a request, but as the admin. A refusal is one LogLine.</summary>
    public IReadOnlyList<HostCommand> SetByHost(string key, string value)
    {
        var spec = _modules.FindKey(key);
        if (spec == null) return One(new LogLine("Bilinmeyen ayar."));
        if (!TryModule(() => spec.Validate(value), key, null, out var error, out var crash)) return One(crash!);
        if (error != null) return One(new LogLine(error));
        var o = new List<HostCommand>();
        if (ApplyState(o, key, value)) Write(HostName, AuditKind.Settings, Describe(spec, value));
        return o;
    }

    /// <summary>
    /// Gives a user a guest role (never the admin's), whether that user is here or not. Empty when nothing changed.
    /// </summary>
    public IReadOnlyList<HostCommand> AssignRole(string userId, string roleId)
    {
        var user = _access.Find(userId);
        if (user == null || !_access.AssignRole(userId, roleId)) return None;
        Write(HostName, AuditKind.People, $"{user.Name} artık {_access.RoleOf(user).Name}", user.Id);
        return Refresh(g => g.MemberKey == user.Key); // the same user may be on two connections
    }

    /// <summary>Opens or closes one feature for a role. It holds from the next message on. Empty when nothing changed.</summary>
    public IReadOnlyList<HostCommand> SetFeature(string roleId, string featureId, bool allowed)
    {
        if (!_access.SetFeature(roleId, featureId, allowed)) return None;
        string feature = featureId;
        foreach (var f in _access.Catalog.Features)
            if (f.Id == featureId) feature = f.Name;
        Write(HostName, AuditKind.Settings, $"{_access.Catalog.RoleName(roleId)}: {feature} {(allowed ? "açıldı" : "kapandı")}");
        return Refresh(g => _access.RoleOf(g.MemberKey).Id == roleId);
    }

    /// <summary>Forgets a user who is not here. Next time that player is new and gets the default role. A banned user stays: LogLine.</summary>
    public IReadOnlyList<HostCommand> ForgetUser(string userId)
    {
        var user = _access.Find(userId);
        if (user == null || _guests.Exists(g => g.MemberKey == user.Key)) return None;
        if (!_room.Forget(userId)) return One(new LogLine(RoomNet.LiftFirst));
        if (!_access.Forget(userId)) return None;
        Write(HostName, AuditKind.People, user.Name + " listeden silindi", userId);
        return One(new UsersChanged());
    }

    /// <summary>Sends the affected guests their role and features again, with the same key.</summary>
    private IReadOnlyList<HostCommand> Refresh(Predicate<Guest> affected)
    {
        var o = new List<HostCommand>();
        foreach (var g in _guests)
            if (g.Live && affected(g))
            {
                o.Add(Welcome(g));
                TellGoal(o, g, evenNone: false);
            }
        o.Add(new UsersChanged());
        return o;
    }

    /// <summary>The host's own action, run as the admin with MemberKey "". A refusal is one LogLine.</summary>
    public IReadOnlyList<HostCommand> ActByHost(string module, string name, string data)
    {
        var spec = _modules.FindAction(module, name);
        if (spec == null) return One(new LogLine("Bilinmeyen işlem."));
        var ctx = new ActionContext("", _access.Catalog.Admin.Id, data, _state);
        var where = module + "/" + name;
        if (!TryModule(() => spec.Handle(ctx), where, ctx.MemberKey, out var outcome, out var crash)) return One(crash!);
        if (outcome?.Error != null) return One(new LogLine(outcome.Error));
        if (!CheckOutcome(outcome, where, ctx.MemberKey, out crash)) return One(crash!);
        var o = new List<HostCommand>();
        ApplyOutcome(o, outcome, sender: null);
        return o;
    }

    private IReadOnlyList<HostCommand> OnHello(Guest g, string body, bool viaIpGate, double now)
    {
        if (!Json.TryRead<HelloBody>(body, out var hello) || hello == null) return None;
        g.HelloName = RoomRules.Clean(hello.PlayerName, 64);
        g.Platform = RoomRules.Clean(hello.Platform, 32);
        g.ModVersion = RoomRules.Clean(hello.ModVersion, 32);
        g.ViaIpGate |= viaIpGate;
        g.SeesRoom = hello.Supports?.Contains(RoomNet.Id) == true;
        g.SeesGuide = hello.Supports?.Contains(GuideNet.Id) == true;

        // Every other known connection is still in the game, accepted or not (HandshakeRules.ServerFull).
        var reason = HandshakeRules.RejectReason(hello, _facts, viaIpGate, _guests.Count - 1);
        if (reason == null && _room.BanOf(IdOfKey(hello.MemberKey), g.Account) is { } ban) reason = BanText(ban);
        if (reason != null)
        {
            // Reject reasons never contain the invite password.
            var who = g.Name.Length > 0 ? g.Name : FormattableString.Invariant($"{g.Id} numaralı bağlantı");
            var o = new List<HostCommand>();
            Refuse(o, g, reason, now);
            o.Add(new LogLine($"{who} reddedildi: {reason}"));
            // Counted now: a guest that leaves before its kick has still been in the world without the password.
            if (reason == HandshakeRules.WrongPassword) CountEnding(o, g, now);
            return o;
        }

        var name = g.DisplayName;
        g.MemberKey = _access.SignIn(hello.MemberKey, name).Key;
        var joined = new List<HostCommand>
        {
            Welcome(g),
            new LogLine($"{name} katıldı ({g.Platform}, CandyLoader {g.ModVersion})"),
            new UsersChanged(),
        };
        Arrived(joined, g);
        TellGoal(joined, g, evenNone: false);
        return joined;
    }

    private IReadOnlyList<HostCommand> OnRequest(Guest g, string body)
    {
        if (!Json.TryRead<RequestBody>(body, out var req) || req == null || req.Key == null || req.Value == null) return None;
        var spec = _modules.FindKey(req.Key);
        if (spec == null) return One(Result(g, req.ReqId, "Bilinmeyen ayar."));
        if (!_access.Allows(g.MemberKey, spec.EditFeature)) return One(Result(g, req.ReqId, "Bunu değiştirme yetkin yok."));
        if (!TryModule(() => spec.Validate(req.Value), req.Key, null, out var error, out var crash))
            return new HostCommand[] { Result(g, req.ReqId, ServerError), crash! };
        if (error != null) return One(Result(g, req.ReqId, error));

        var o = new List<HostCommand> { Result(g, req.ReqId, null) };
        if (ApplyState(o, req.Key, req.Value)) Write(g.DisplayName, AuditKind.Settings, Describe(spec, req.Value));
        return o;
    }

    private IReadOnlyList<HostCommand> OnAction(Guest g, string body, double now)
    {
        if (!Json.TryRead<ActionBody>(body, out var act) || act == null ||
            act.Module == null || act.Name == null || act.Data == null) return None;
        if (act.Module == RoomNet.Id) return OnRoomAction(g, act, now);
        if (act.Module == GuideNet.Id) return OnGuideAction(g, act, now);
        var spec = _modules.FindAction(act.Module, act.Name);
        if (spec == null) return One(Result(g, act.ActId, "Bilinmeyen işlem."));
        if (!_access.Allows(g.MemberKey, spec.Feature)) return One(Result(g, act.ActId, "Bunu yapma yetkin yok."));
        var ctx = new ActionContext(g.MemberKey!, _access.RoleOf(g.MemberKey).Id, act.Data, _state);
        var where = act.Module + "/" + act.Name;
        if (!TryModule(() => spec.Handle(ctx), where, ctx.MemberKey, out var outcome, out var crash))
            return new HostCommand[] { Result(g, act.ActId, ServerError), crash! };
        if (outcome?.Error != null) return One(Result(g, act.ActId, outcome.Error));
        if (!CheckOutcome(outcome, where, ctx.MemberKey, out crash))
            return new HostCommand[] { Result(g, act.ActId, ServerError), crash! };

        var o = new List<HostCommand> { Result(g, act.ActId, null) };
        ApplyOutcome(o, outcome, g);
        return o;
    }

    /// <summary>
    /// Judges a whole outcome before any of it is applied, so a module bug never leaves half an action behind:
    /// the outcome and its three lists must exist, every event must be complete, and every state change must
    /// name a known key with a value its validator accepts. A bad outcome becomes a LogLine naming the
    /// module/action; it carries no value and no validator text, because both may echo peer data.
    /// </summary>
    private bool CheckOutcome([NotNullWhen(true)] ActionOutcome? outcome, string where, string? memberKey, out LogLine? crash)
    {
        if (!TryModule(() => OutcomeFault(outcome), where, memberKey, out var fault, out crash)) return false;
        if (fault == null) return true;
        crash = new LogLine($"Modül hatası ({where}): geçersiz sonuç: {fault}");
        return false;
    }

    /// <summary>What is wrong with the outcome, or null. Runs module validators, so it may throw.</summary>
    private string? OutcomeFault(ActionOutcome? outcome)
    {
        if (outcome == null) return "sonuç yok";
        if (outcome.Broadcast == null || outcome.ToSender == null || outcome.StateChanges == null) return "liste yok";
        foreach (var e in outcome.Broadcast)
            if (!Complete(e)) return "boş olay";
        foreach (var e in outcome.ToSender)
            if (!Complete(e)) return "boş olay";
        foreach (var (key, value) in outcome.StateChanges)
        {
            var spec = key == null ? null : _modules.FindKey(key);
            if (spec == null) return "bilinmeyen ayar";
            if (value == null || spec.Validate(value) != null) return spec.Key + " değeri geçersiz";
        }
        return null;
    }

    private static bool Complete(EventBody? e) => e != null && e.Module != null && e.Name != null && e.Data != null;

    /// <summary>
    /// Applies an outcome CheckOutcome passed. State changes go out before the events, so whoever handles an event already sees the state it produced.
    /// Broadcast events reach every accepted guest and the host; ToSender events reach only the sender
    /// (the host itself when sender is null).
    /// </summary>
    private void ApplyOutcome(List<HostCommand> o, ActionOutcome outcome, Guest? sender)
    {
        foreach (var (key, value) in outcome.StateChanges) ApplyState(o, key, value);
        foreach (var e in outcome.Broadcast)
        {
            foreach (var x in _guests)
                if (x.Live) o.Add(Send(x.Id, MsgType.Event, e));
            o.Add(new LocalEvent(e));
        }
        foreach (var e in outcome.ToSender)
            o.Add(sender == null ? new LocalEvent(e) : Send(sender.Id, MsgType.Event, e));
    }

    /// <summary>True when the value changed.</summary>
    private bool ApplyState(List<HostCommand> o, string key, string value)
    {
        var (entry, changed) = _state.Set(key, value);
        if (!changed) return false;
        foreach (var x in _guests)
            if (x.Live) o.Add(Send(x.Id, MsgType.State, entry));
        o.Add(new StateChanged(entry));
        return true;
    }

    /// <summary>
    /// Runs module-supplied code (a validator or an action handler). An exception does not escape: it becomes
    /// a LogLine naming the key or module/action, and the caller changes no state. The exception message is
    /// redacted, because the runtime itself writes member keys into it (e.g. KeyNotFoundException).
    /// </summary>
    private bool TryModule<T>(Func<T> call, string where, string? memberKey, out T result, out LogLine? crash)
    {
        try
        {
            result = call();
            crash = null;
            return true;
        }
        catch (Exception ex)
        {
            result = default!;
            crash = new LogLine($"Modül hatası ({where}): {ex.GetType().Name}: {RedactKeys(ex.Message ?? "", memberKey)}");
            return false;
        }
    }

    /// <summary>
    /// Replaces every known user key, plus memberKey, with "***". Longest first, so a key that
    /// contains another key is not left half-visible.
    /// </summary>
    private string RedactKeys(string text, string? memberKey)
    {
        var keys = new List<string>();
        foreach (var u in _access.Users)
            if (!string.IsNullOrEmpty(u.Key)) keys.Add(u.Key);
        if (!string.IsNullOrEmpty(memberKey)) keys.Add(memberKey!);
        keys.Sort((a, b) => b.Length.CompareTo(a.Length));
        foreach (var k in keys) text = text.Replace(k, "***", StringComparison.Ordinal);
        return text;
    }

    private void KickNow(List<HostCommand> o, Guest g, string reason, bool log = false)
    {
        g.Kicked = true;
        g.KickAt = null;
        o.Add(new Kick(g.Id, reason));
        if (log) o.Add(new LogLine(reason));
    }

    /// <summary>One connection ended without a valid password; the fifth from the IP gate in ten minutes closes it.</summary>
    private void CountEnding(List<HostCommand> o, Guest g, double now)
    {
        if (_attempts.Record(g.ViaIpGate, now)) o.Add(new CloseGate());
    }

    /// <summary>The only message that carries a member key, and only to that member.</summary>
    private SendTo Welcome(Guest g)
    {
        var role = _access.RoleOf(g.MemberKey);
        return Send(g.Id, MsgType.Welcome, new WelcomeBody
        {
            RoleId = role.Id,
            RoleName = role.Name,
            Features = new List<string>(_access.FeaturesOf(role.Id)),
            MemberKey = g.MemberKey!,
            WorldId = _access.RealmId,
            Snapshot = new List<StateEntry>(_state.Snapshot()),
        });
    }

    private SendTo Result(Guest g, long id, string? error) =>
        Send(g.Id, MsgType.Result, new ResultBody { ReqId = id, Ok = error == null, Error = error });

    private SendTo Send<T>(int connId, MsgType type, T body) =>
        new(connId, new NetMessage(Dir.ToClient, type, ++_seq, Json.Write(body)));

    private Guest? Find(int connId)
    {
        foreach (var g in _guests)
            if (g.Id == connId) return g;
        return null;
    }

    private static HostCommand[] One(HostCommand c) => new[] { c };
}
