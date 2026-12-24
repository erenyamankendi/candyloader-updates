#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CandyLoader.Access.Domain;

namespace CandyLoader.Logic.Net;

/// <summary>Keeping order: warnings, removals, bans, announcements and the lists that go with them.</summary>
public sealed partial class HostSession
{
    private const int BurstActions = 5;
    private const double BurstSeconds = 10, AnnounceSeconds = 30, CountSeconds = 60, ListSeconds = 15, ListPause = 1;

    /// <summary>Who asks. Guest is null for the owner, whom neither rank nor limits hold back.</summary>
    private readonly record struct Actor(string Id, string Name, string RoleId, Guest? Guest);

    private sealed class Pace
    {
        public readonly Queue<double> Actions = new();
        public double NextAnnouncement;
    }

    private readonly Dictionary<string, Pace> _paces = new(StringComparer.Ordinal); // by user id, so reconnecting resets nothing
    private bool _listsDirty = true;
    private double _nextLists, _nextRefresh, _nextCount;

    /// <summary>The owner's name, as it is written into the log and shown to the others.</summary>
    public string HostName { get; set; } = "";

    // ---- what the screens show ----

    /// <summary>Everybody known, in the order of Users.</summary>
    public IReadOnlyList<PersonItem> People()
    {
        var list = new List<PersonItem>();
        foreach (var u in Users)
        {
            var r = _room.RecordOf(u.Id);
            var g = _guests.Find(x => IsHere(x) && UserIdOf(x.Id) == u.Id);
            list.Add(new PersonItem
            {
                Id = u.Id, Name = u.Name, Role = u.RoleId, Online = u.Online,
                Platform = g?.Platform ?? "", RttMs = g?.RttMs ?? 0,
                FirstUtc = r.FirstUtc, LastUtc = r.LastUtc, Seconds = r.Seconds,
                Warnings = r.Warnings.Count, LastSeen = r.Warnings.Count == 0 || r.Warnings[^1].Seen,
                Steam = r.Account != null, Code = g?.ViaIpGate == true, Old = g is { SeesRoom: false },
            });
        }
        return list;
    }

    /// <summary>The bans in force, newest first. viewerId: a guest's user id, or null for the owner.</summary>
    public IReadOnlyList<BanItem> Bans(string? viewerId = null) => _room.Bans.Select(b => new BanItem
    {
        Id = b.Id, Name = b.Name, Reason = b.Reason, By = b.ByName, UntilUtc = b.UntilUtc,
        MayLift = viewerId == null || b.ById == viewerId,
    }).ToList();

    private static bool IsHere(Guest g) => g.Accepted && !g.Closing;

    // ---- requests ----

    /// <summary>The owner's own action. error is null when it was done.</summary>
    public IReadOnlyList<HostCommand> RoomByHost(string name, RoomRequest request, double now, out string? error)
    {
        var o = new List<HostCommand>();
        error = Do(o, new Actor("", HostName, _access.Catalog.Admin.Id, null), name, request, now);
        return o;
    }

    private IReadOnlyList<HostCommand> OnRoomAction(Guest g, ActionBody act, double now)
    {
        if (!Json.TryRead<RoomRequest>(act.Data, out var request) || request == null) return One(Result(g, act.ActId, RoomNet.BadRequest));
        var o = new List<HostCommand>();
        var error = Do(o, new Actor(UserIdOf(g.Id)!, g.DisplayName, _access.RoleOf(g.MemberKey).Id, g), act.Name, request, now);
        o.Insert(0, Result(g, act.ActId, error));
        return o;
    }

    /// <summary>The error, or null when it was done. The right comes first, then the person, then the pace.</summary>
    private string? Do(List<HostCommand> o, Actor by, string name, RoomRequest r, double now)
    {
        switch (name)
        {
            case RoomNet.Warn:
            case RoomNet.Kick:
            case RoomNet.Ban:
                if (!May(by, name)) return RoomNet.NotAllowed;
                var user = string.IsNullOrEmpty(r.User) ? null : _access.Find(r.User);
                if (user == null) return RoomNet.Unknown;
                if (!RoomRules.MayTarget(_access.Catalog, by.RoleId, _access.RoleOf(user).Id)) return RoomNet.TooHigh;
                return name == RoomNet.Warn ? DoWarn(o, by, user, r, now)
                    : name == RoomNet.Kick ? DoKick(o, by, user, now) : DoBan(o, by, user, r, now);
            case RoomNet.Unban:
                if (!May(by, RoomNet.Ban)) return RoomNet.NotAllowed;
                var ban = _room.FindBan(r.Ban ?? "");
                if (ban == null) return RoomNet.NoBan;
                if (by.Guest != null && ban.ById != by.Id) return RoomNet.NotYourBan;
                if (TooFast(by, now)) return RoomNet.TooFast;
                _room.Lift(ban.Id);
                Write(by, AuditKind.People, ban.Name + " yasağı kaldırıldı", ban.UserId);
                return null;
            case RoomNet.Announce:
                return May(by, RoomNet.Announce) ? DoAnnounce(o, by, r, now) : RoomNet.NotAllowed;
            case RoomNet.Seen:
                if (by.Guest == null || !_room.Seen(by.Id, r.Id ?? "")) return RoomNet.BadRequest;
                _listsDirty = true;
                TellWarning(o, by.Guest, by.Id);
                return null;
            default:
                return "Bilinmeyen işlem.";
        }
    }

    private bool May(Actor by, string action) => by.Guest == null || _access.Allows(by.Guest.MemberKey, RoomNet.Id + "." + action);

    private bool TooFast(Actor by, double now)
    {
        if (by.Guest == null) return false;
        var times = PaceOf(by).Actions;
        while (times.Count > 0 && now - times.Peek() >= BurstSeconds) times.Dequeue();
        if (times.Count >= BurstActions) return true;
        times.Enqueue(now);
        return false;
    }

    private Pace PaceOf(Actor by)
    {
        if (!_paces.TryGetValue(by.Id, out var pace)) _paces[by.Id] = pace = new Pace();
        return pace;
    }

    private string? DoWarn(List<HostCommand> o, Actor by, User user, RoomRequest r, double now)
    {
        string reason = RoomRules.Clean(r.Reason, RoomRules.MaxReason);
        if (reason.Length == 0) return RoomNet.NoReason;
        var here = _guests.Where(g => IsHere(g) && g.MemberKey == user.Key).ToList();
        if (here.Count > 0 && !here.Exists(g => g.SeesRoom)) return RoomNet.OldVersion;
        if (TooFast(by, now)) return RoomNet.TooFast;
        bool first = _room.Unseen(user.Id) == null;
        _room.Warn(user.Id, reason, by.Name);
        // One at a time: the next one follows when this one is confirmed.
        if (first) foreach (var g in here) TellWarning(o, g, user.Id);
        Write(by, AuditKind.People, user.Name + " uyarıldı · " + reason, user.Id);
        return null;
    }

    private void TellWarning(List<HostCommand> o, Guest g, string userId)
    {
        if (g.SeesRoom && _room.Unseen(userId) is { } w)
            o.Add(Tell(g, RoomNet.Warning, new WarningBody { Id = w.Id, Reason = w.Reason, By = w.By }));
    }

    private string? DoKick(List<HostCommand> o, Actor by, User user, double now)
    {
        var here = _guests.Where(g => IsHere(g) && g.MemberKey == user.Key).ToList();
        if (here.Count == 0) return RoomNet.NotHere;
        if (TooFast(by, now)) return RoomNet.TooFast;
        foreach (var g in here)
            SeeOff(o, g, now, "Odadan çıkarıldın", by.Name + " seni çıkardı. İstersen yeniden katılabilirsin.", "Odadan çıkarıldı.");
        Write(by, AuditKind.People, user.Name + " çıkarıldı", user.Id);
        return null;
    }

    private string? DoBan(List<HostCommand> o, Actor by, User user, RoomRequest r, double now)
    {
        string reason = RoomRules.Clean(r.Reason, RoomRules.MaxReason);
        if (reason.Length == 0) return RoomNet.NoReason;
        BanSpan? span = r.Span switch { "hour" => BanSpan.Hour, "day" => BanSpan.Day, "forever" => BanSpan.Forever, _ => null };
        if (span == null) return RoomNet.NoSpan;
        string? account = _room.RecordOf(user.Id).Account;
        // The ban holds the account, so it reaches everybody known by it: an old record of an equal is that equal.
        if (by.Guest != null && account != null && _access.Users.Any(u => _room.RecordOf(u.Id).Account == account
                && !RoomRules.MayTarget(_access.Catalog, by.RoleId, _access.RoleOf(u).Id))) return RoomNet.TooHigh;
        if (_room.BanOf(user.Id, account) != null) return RoomNet.AlreadyBanned;
        if (TooFast(by, now)) return RoomNet.TooFast;
        var ban = _room.BanUser(user.Id, user.Name, reason, span.Value, by.Id, by.Name, account)!;
        foreach (var g in _guests)
        {
            if (g.Closing) continue;
            if (g.MemberKey == user.Key || account != null && g.Account == account)
            {
                if (g.Accepted) SeeOff(o, g, now, "Yasaklandın", reason + " · " + PhoneText.Left(ban.UntilUtc, _room.UtcNow), "Yasaklandı.");
                else if (g.SpawnedAt != null) Refuse(o, g, BanText(ban), now);
            }
        }
        // Otherwise an old code would let the same person in as somebody new. Those inside are not affected.
        o.Add(new RenewInvite());
        string length = span switch { BanSpan.Hour => "1 saat", BanSpan.Day => "1 gün", _ => "süresiz" };
        Write(by, AuditKind.People, $"{user.Name} yasaklandı · {length} · {reason}", user.Id);
        return null;
    }

    private string? DoAnnounce(List<HostCommand> o, Actor by, RoomRequest r, double now)
    {
        string text = RoomRules.Clean(r.Text, RoomRules.MaxAnnouncement);
        if (text.Length == 0) return RoomNet.NoText;
        if (by.Guest != null)
        {
            if (now < PaceOf(by).NextAnnouncement) return RoomNet.WaitToAnnounce;
            if (TooFast(by, now)) return RoomNet.TooFast;
            PaceOf(by).NextAnnouncement = now + AnnounceSeconds;
        }
        var notice = new NoticeBody { Title = "Oda duyurusu", Text = text };
        foreach (var g in _guests)
            if (IsHere(g) && g.SeesRoom) o.Add(Tell(g, RoomNet.Notice, notice));
        // Also for whoever wrote it: they see what everybody sees.
        o.Add(new LocalEvent(Event(RoomNet.Notice, notice)));
        Write(by, AuditKind.People, "Duyuru: " + text);
        return null;
    }

    private void Write(Actor by, AuditKind kind, string text, string aboutId = "") => Write(by.Name, kind, text, aboutId);

    private void Write(string by, AuditKind kind, string text, string aboutId = "")
    {
        _room.Record(by, kind, text, aboutId);
        _listsDirty = true;
    }

    private static string Describe(StateKeySpec spec, string value) => spec.Describe?.Invoke(value) ?? spec.Key;

    // ---- on the way in and out ----

    /// <summary>
    /// The owner sends away a connection that has not joined; a manager may not, because nobody knows yet who it is.
    /// Empty when it joined meanwhile or is gone. serial: from GuestInfo, when somebody else may have got the number since.
    /// </summary>
    public IReadOnlyList<HostCommand> KickPending(int connId, double now, long? serial = null)
    {
        var g = Find(connId);
        if (g == null || g.Accepted || g.Closing || serial != null && serial != g.Serial) return None;
        var o = new List<HostCommand>();
        string who = g.DisplayName.Length > 0 ? g.DisplayName : "Bağlanan oyuncu";
        if (g.SpawnedAt != null) Refuse(o, g, "Oyun sahibi seni odadan çıkardı.", now);
        else KickNow(o, g, "Odadan çıkarıldı.");
        Write(HostName, AuditKind.People, who + " çıkarıldı");
        return o;
    }

    private string BanText(Ban ban) => $"Yasaklısın: {ban.Reason} · {PhoneText.Left(ban.UntilUtc, _room.UtcNow)}";

    /// <summary>Says why, then ends the connection two seconds later.</summary>
    private void Refuse(List<HostCommand> o, Guest g, string reason, double now)
    {
        g.KickAt = now + KickDelayAfterReject;
        g.KickReason = reason;
        o.Add(Send(g.Id, MsgType.Reject, new RejectBody { Reason = reason }));
    }

    private void SeeOff(List<HostCommand> o, Guest g, double now, string title, string text, string kickReason)
    {
        if (g.SeesRoom) o.Add(Tell(g, RoomNet.Leaving, new NoticeBody { Title = title, Text = text }));
        g.KickAt = now + KickDelayAfterReject;
        g.KickReason = kickReason;
    }

    private void Arrived(List<HostCommand> o, Guest g)
    {
        string id = UserIdOf(g.Id)!;
        g.VisitorId = id;
        _room.Arrived(id, g.Account);
        _listsDirty = true;
        TellWarning(o, g, id);
    }

    private void Left(Guest g)
    {
        if (g.VisitorId == null) return;
        _room.Left(g.VisitorId);
        g.VisitorId = null;
        _listsDirty = true;
    }

    // ---- by the clock ----

    private void TickRoom(List<HostCommand> o, double now)
    {
        if (now >= _nextCount)
        {
            _nextCount = now + CountSeconds;
            _room.CountTime();
        }
        if (now < _nextLists || !_listsDirty && now < _nextRefresh) return;
        _listsDirty = false;
        _nextLists = now + ListPause;
        _nextRefresh = now + ListSeconds; // ping and time go stale without any event
        IReadOnlyList<PersonItem>? people = null;
        foreach (var g in _guests)
        {
            if (!IsHere(g) || !g.SeesRoom) continue;
            if (!RoomFeatures.Any(f => _access.Allows(g.MemberKey, f))) continue;
            people ??= People();
            int pages = PagesOf(people.Count);
            for (int p = 0; p < pages; p++)
                o.Add(Tell(g, RoomNet.People, new PeoplePage { Page = p, Pages = pages, Owner = HostName, You = UserIdOf(g.Id) ?? "", Items = PageOf(people, p) }));
            if (!_access.Allows(g.MemberKey, ScheduleAccess.Ban)) continue;
            var bans = Bans(UserIdOf(g.Id));
            pages = PagesOf(bans.Count);
            for (int p = 0; p < pages; p++)
                o.Add(Tell(g, RoomNet.Bans, new BansPage { Page = p, Pages = pages, Items = PageOf(bans, p) }));
        }
    }

    private static readonly string[] RoomFeatures = { ScheduleAccess.Warn, ScheduleAccess.Kick, ScheduleAccess.Ban, ScheduleAccess.Announce };

    private static int PagesOf(int count) => Math.Max(1, (count + RoomNet.PageSize - 1) / RoomNet.PageSize);
    private static List<T> PageOf<T>(IReadOnlyList<T> all, int page) => all.Skip(page * RoomNet.PageSize).Take(RoomNet.PageSize).ToList();

    private SendTo Tell<T>(Guest g, string name, T body) => Send(g.Id, MsgType.Event, Event(name, body));
    private static EventBody Event<T>(string name, T body) => new() { Module = RoomNet.Id, Name = name, Data = Json.Write(body) };
}
