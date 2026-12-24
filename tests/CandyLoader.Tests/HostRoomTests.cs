using CandyLoader.Access.Application;
using CandyLoader.Access.Domain;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

/// <summary>Warnings, removals, bans and announcements as the host's session decides them.</summary>
public class HostRoomTests
{
    private const string Steam1 = "steam:76561198000000001", Steam2 = "steam:76561198000000002";

    private readonly MemoryRoomStore _store = new();
    private readonly RoomService _room;
    private readonly AccessService _access;
    private readonly HostSession _host;
    private DateTime _utc = new(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc);
    private double _now = 1;
    private int _keys, _ids;
    private long _act;

    public HostRoomTests()
    {
        _room = new RoomService(_store, () => _utc, () => "id" + ++_ids);
        _access = TestAccess.New("w1", () => "secret-key-" + ++_keys);
        var modules = new ModuleSet(new[] { SlotNet.Module(SlotNet.Encode(5, 100), () => new[] { 5, 10 }), PlinkoNet.Spec(_ => 0, () => _now) });
        var state = new WorldState();
        modules.SeedDefaults(state);
        _host = new HostSession(modules, state, _access,
            new ServerFacts(Protocol.Version, "0.4.8f8", modules.Versions(), modules.Names(), "pw", 0), _room) { HostName = "Yaman" };
        _modules = modules.Versions();
    }

    private readonly Dictionary<string, int> _modules;

    // ---- fixture ----

    private HelloBody Hello(string name, string? key, string? password, bool old) => new()
    {
        Protocol = Protocol.Version, ModVersion = "1", GameVersion = "0.4.8f8", Platform = "Steam", PlayerName = name,
        Modules = _modules, MemberKey = key, InvitePassword = password, Supports = old ? new() : new() { RoomNet.Id },
    };

    private IReadOnlyList<HostCommand> SayHello(int conn, string name, string? key = null, bool old = false, bool gate = false, string? password = null) =>
        _host.OnMessage(conn, new NetMessage(Dir.ToServer, MsgType.Hello, 1, Json.Write(Hello(name, key, password, old))), gate, _now);

    /// <summary>Connects, spawns and joins; returns the user's id.</summary>
    private string Join(int conn, string name, string role = "oyuncu", string? key = null, string? account = null, bool old = false)
    {
        _host.OnConnected(conn, _now, false, account);
        _host.OnPlayerSpawned(conn, name, _now);
        SayHello(conn, name, key, old);
        string id = _host.UserIdOf(conn) ?? throw new InvalidOperationException(name + " did not join");
        if (role != "oyuncu") _host.AssignRole(id, role);
        return id;
    }

    private IReadOnlyList<HostCommand> Ask(int conn, string name, RoomRequest request) =>
        _host.OnMessage(conn, new NetMessage(Dir.ToServer, MsgType.Action, 1, Json.Write(new ActionBody
            { ActId = ++_act, Module = RoomNet.Id, Name = name, Data = Json.Write(request) })), false, _now);

    private IReadOnlyList<HostCommand> Owner(string name, RoomRequest request, out string? error) => _host.RoomByHost(name, request, _now, out error);

    private static string? Error(IReadOnlyList<HostCommand> cmds) => Result(cmds).Error;
    private static ResultBody Result(IReadOnlyList<HostCommand> cmds)
    {
        var sent = Assert.Single(cmds.OfType<SendTo>(), s => s.Msg.Type == MsgType.Result);
        Assert.True(Json.TryRead<ResultBody>(sent.Msg.Body, out var r));
        return r!;
    }

    private static List<(int Conn, string Data)> Events(IEnumerable<HostCommand> cmds, string name) =>
        cmds.OfType<SendTo>().Where(s => s.Msg.Type == MsgType.Event).Select(s =>
        {
            Assert.True(Json.TryRead<EventBody>(s.Msg.Body, out var e));
            return (s.ConnId, e!.Module == RoomNet.Id && e.Name == name ? e.Data : null!);
        }).Where(x => x.Item2 != null).ToList();

    private static T Read<T>(string data)
    {
        Assert.True(Json.TryRead<T>(data, out var v));
        return v!;
    }

    private void Allow(string feature, bool on = true) => _host.SetFeature("yonetici", feature, on);
    private List<HostCommand> Later(double seconds) { _now += seconds; return _host.Tick(_now).ToList(); }

    private static string Reject(IEnumerable<HostCommand> cmds)
    {
        var sent = Assert.Single(cmds.OfType<SendTo>());
        Assert.Equal(MsgType.Reject, sent.Msg.Type);
        return Read<RejectBody>(sent.Msg.Body).Reason;
    }

    // ---- warnings ----

    [Fact]
    public void Manager_warns_a_player_who_sees_it_and_confirms()
    {
        Join(1, "Ada", "yonetici");
        string mert = Join(2, "Mert");
        var cmds = Ask(1, RoomNet.Warn, new() { User = mert, Reason = "Kaba\nkonuşma" });
        Assert.True(Result(cmds).Ok);
        var (conn, data) = Assert.Single(Events(cmds, RoomNet.Warning));
        Assert.Equal(2, conn);
        var w = Read<WarningBody>(data);
        Assert.Equal(("Kaba konuşma", "Ada"), (w.Reason, w.By));
        Assert.Equal("Mert uyarıldı · Kaba konuşma", _room.Audit[0].Text);
        Assert.Equal(("Ada", mert), (_room.Audit[0].By, _room.Audit[0].AboutId));

        Assert.False(Result(Ask(1, RoomNet.Seen, new() { Id = w.Id })).Ok);
        Assert.NotNull(_room.Unseen(mert));
        Assert.True(Result(Ask(2, RoomNet.Seen, new() { Id = w.Id })).Ok);
        Assert.Null(_room.Unseen(mert));
    }

    [Fact]
    public void The_next_unseen_warning_follows_the_confirmed_one()
    {
        string mert = Join(2, "Mert");
        Owner(RoomNet.Warn, new() { User = mert, Reason = "bir" }, out _);
        Owner(RoomNet.Warn, new() { User = mert, Reason = "iki" }, out _);
        var cmds = Ask(2, RoomNet.Seen, new() { Id = _room.Unseen(mert)!.Id });
        Assert.Equal("iki", Read<WarningBody>(Assert.Single(Events(cmds, RoomNet.Warning)).Data).Reason);
    }

    [Fact]
    public void Nobody_reaches_an_equal_oneself_or_the_owner()
    {
        string ada = Join(1, "Ada", "yonetici"), can = Join(2, "Can", "yonetici");
        foreach (string target in new[] { can, ada })
        {
            Assert.Equal(RoomNet.TooHigh, Error(Ask(1, RoomNet.Warn, new() { User = target, Reason = "x" })));
            Assert.Equal(RoomNet.TooHigh, Error(Ask(1, RoomNet.Kick, new() { User = target })));
        }
        Assert.Equal(RoomNet.Unknown, Error(Ask(1, RoomNet.Kick, new() { User = "" })));
        Assert.Equal(RoomNet.Unknown, Error(Ask(1, RoomNet.Kick, new() { User = "secret-key-2" })));
        Assert.Empty(Later(3).OfType<Kick>());
    }

    [Fact]
    public void Without_the_right_nothing_happens()
    {
        Join(1, "Ada", "yonetici");
        string mert = Join(2, "Mert"), ece = Join(3, "Ece");
        Assert.Equal(RoomNet.NotAllowed, Error(Ask(1, RoomNet.Ban, new() { User = mert, Reason = "x", Span = "day" })));
        Assert.Equal(RoomNet.NotAllowed, Error(Ask(1, RoomNet.Announce, new() { Text = "x" })));
        Assert.Equal(RoomNet.NotAllowed, Error(Ask(1, RoomNet.Unban, new() { Ban = "id1" })));
        foreach (string name in new[] { RoomNet.Warn, RoomNet.Kick, RoomNet.Ban, RoomNet.Announce, RoomNet.Unban })
            Assert.Equal(RoomNet.NotAllowed, Error(Ask(2, name, new() { User = ece, Reason = "x", Span = "day", Text = "x", Ban = "x" })));
        Assert.Equal("Bilinmeyen işlem.", Error(Ask(1, "note", new() { User = mert, Text = "x" })));
        Assert.Empty(_room.Bans);
    }

    [Fact]
    public void A_right_taken_away_holds_at_once_and_the_list_stops()
    {
        Join(1, "Ada", "yonetici");
        string mert = Join(2, "Mert");
        Assert.Contains(Events(Later(1), RoomNet.People), e => e.Conn == 1);
        Allow("room.kick", false); Allow("room.warn", false);
        Assert.Equal(RoomNet.NotAllowed, Error(Ask(1, RoomNet.Kick, new() { User = mert })));
        Assert.Empty(Events(Later(60), RoomNet.People));
    }

    [Fact]
    public void A_warning_for_somebody_away_waits_for_them()
    {
        string mert = Join(2, "Mert");
        _host.OnDisconnected(2);
        Owner(RoomNet.Warn, new() { User = mert, Reason = "bekleyen" }, out var error);
        Assert.Null(error);
        _host.OnConnected(3, _now); _host.OnPlayerSpawned(3, "Mert", _now);
        var cmds = SayHello(3, "Mert", "secret-key-1").ToList();
        int welcome = cmds.FindIndex(c => c is SendTo { Msg.Type: MsgType.Welcome }), warning = cmds.FindIndex(c => c is SendTo { Msg.Type: MsgType.Event });
        Assert.True(welcome >= 0 && warning > welcome);
        Assert.Equal("bekleyen", Read<WarningBody>(Assert.Single(Events(cmds, RoomNet.Warning)).Data).Reason);
    }

    [Fact]
    public void An_old_version_cannot_be_warned_but_can_be_removed()
    {
        string eski = Join(1, "Eski", old: true);
        Owner(RoomNet.Warn, new() { User = eski, Reason = "x" }, out var error);
        Assert.Equal(RoomNet.OldVersion, error);
        Assert.Empty(_room.RecordOf(eski).Warnings);
        Owner(RoomNet.Kick, new() { User = eski }, out error);
        Assert.Null(error);
        Assert.Single(Later(2).OfType<Kick>());
    }

    [Theory]
    [InlineData("")] [InlineData("  \n ")]
    public void An_empty_reason_is_refused(string reason)
    {
        string mert = Join(2, "Mert");
        Owner(RoomNet.Warn, new() { User = mert, Reason = reason }, out var error);
        Assert.Equal(RoomNet.NoReason, error);
        Owner(RoomNet.Ban, new() { User = mert, Reason = reason, Span = "day" }, out error);
        Assert.Equal(RoomNet.NoReason, error);
    }

    // ---- removing ----

    [Fact]
    public void Removal_is_said_first_and_done_two_seconds_later()
    {
        Join(1, "Ada", "yonetici");
        string mert = Join(2, "Mert");
        var cmds = Ask(1, RoomNet.Kick, new() { User = mert });
        Assert.Equal(2, Assert.Single(Events(cmds, RoomNet.Leaving)).Conn);
        Assert.Empty(cmds.OfType<Kick>());
        Assert.False(_host.Users.Single(u => u.Id == mert).Online);
        Assert.Empty(Later(1.9).OfType<Kick>());
        Assert.Equal(2, Assert.Single(Later(.2).OfType<Kick>()).ConnId);
        Assert.Equal("Mert çıkarıldı", _room.Audit[0].Text);
    }

    [Fact]
    public void Somebody_who_left_is_not_removed_and_neither_is_the_next_one_with_that_number()
    {
        string mert = Join(2, "Mert");
        _host.OnDisconnected(2);
        Join(2, "Ece");
        Owner(RoomNet.Kick, new() { User = mert }, out var error);
        Assert.Equal(RoomNet.NotHere, error);
        Assert.Empty(Later(3).OfType<Kick>());
    }

    [Fact]
    public void Only_the_owner_removes_a_connection_without_the_mod()
    {
        _host.OnConnected(5, _now); _host.OnPlayerSpawned(5, "Yeni", _now);
        Assert.Contains("çıkardı", Reject(_host.KickPending(5, _now)));
        Assert.Single(Later(2).OfType<Kick>());
        _host.OnConnected(6, _now);
        Assert.IsType<Kick>(_host.KickPending(6, _now)[0]);
        Join(7, "Mert");
        Assert.Empty(_host.KickPending(7, _now));
        Assert.Empty(_host.KickPending(99, _now));
    }

    // ---- bans ----

    [Fact]
    public void A_ban_removes_renews_the_invite_and_holds_against_a_new_key()
    {
        string kaan = Join(1, "kaan", account: Steam1);
        var cmds = Owner(RoomNet.Ban, new() { User = kaan, Reason = "Oyunu bozma", Span = "day" }, out var error);
        Assert.Null(error);
        Assert.Single(cmds.OfType<RenewInvite>());
        Assert.Contains("Oyunu bozma", Assert.Single(Events(cmds, RoomNet.Leaving)).Data);
        Assert.Single(Later(2).OfType<Kick>());
        _host.OnDisconnected(1);
        Assert.Equal("kaan yasaklandı · 1 gün · Oyunu bozma", _room.Audit[0].Text);

        _utc = _utc.AddMinutes(30);
        // Deleted the mod, new name, no key: the transport still says who it is.
        _host.OnConnected(2, _now, false, Steam1);
        string reason = Reject(_host.OnPlayerSpawned(2, "baskasi", _now));
        Assert.Contains("Oyunu bozma", reason);
        Assert.Contains("23 sa kaldı", reason);
        Assert.Empty(SayHello(2, "baskasi"));
        Assert.Single(Later(2).OfType<Kick>());
        Assert.Single(_access.Users);

        _host.OnConnected(3, _now, false, Steam2);
        Assert.Contains(_host.OnPlayerSpawned(3, "Ece", _now), c => c is SendTo { Msg.Type: MsgType.Hi });
    }

    [Fact]
    public void A_banned_user_is_known_by_key_on_the_way_through_the_gate()
    {
        string kaan = Join(1, "kaan");
        Owner(RoomNet.Ban, new() { User = kaan, Reason = "x", Span = "forever" }, out _);
        _host.OnDisconnected(1);
        _host.OnConnected(2, _now, true); _host.OnPlayerSpawned(2, "kaan", _now);
        Assert.Contains("Süresiz", Reject(SayHello(2, "kaan", "secret-key-1", gate: true, password: "pw")));
        Assert.Null(_host.UserIdOf(2));
    }

    [Fact]
    public void A_banned_account_is_stopped_when_its_hello_comes_before_the_spawn()
    {
        string kaan = Join(1, "kaan", account: Steam1);
        Owner(RoomNet.Ban, new() { User = kaan, Reason = "x", Span = "hour" }, out _);
        _host.OnDisconnected(1);
        _host.OnConnected(2, _now, false, Steam1);
        Reject(SayHello(2, "yeni"));
        Assert.Null(_host.UserIdOf(2));
    }

    [Fact]
    public void An_account_known_only_at_the_spawn_is_enough()
    {
        string kaan = Join(1, "kaan", account: Steam1);
        Owner(RoomNet.Ban, new() { User = kaan, Reason = "x", Span = "hour" }, out _);
        _host.OnConnected(2, _now);
        Reject(_host.OnPlayerSpawned(2, "yeni", _now, Steam1));
    }

    [Fact]
    public void Somebody_away_is_banned_with_the_account_last_seen()
    {
        string kaan = Join(1, "kaan", account: Steam1);
        _host.OnDisconnected(1);
        Owner(RoomNet.Ban, new() { User = kaan, Reason = "x", Span = "forever" }, out _);
        Assert.NotNull(_room.BanOf(null, Steam1));
        Owner(RoomNet.Ban, new() { User = kaan, Reason = "x", Span = "forever" }, out var error);
        Assert.Equal(RoomNet.AlreadyBanned, error);
    }

    [Fact]
    public void A_second_connection_of_the_banned_account_waiting_for_its_mod_goes_too()
    {
        string kaan = Join(1, "kaan", account: Steam1);
        _host.OnConnected(2, _now, false, Steam1); _host.OnPlayerSpawned(2, "x", _now);
        Owner(RoomNet.Ban, new() { User = kaan, Reason = "x", Span = "forever" }, out _);
        Assert.Equal(new[] { 1, 2 }, Later(2).OfType<Kick>().Select(k => k.ConnId));
    }

    [Theory]
    [InlineData("")] [InlineData("week")] [InlineData("1")]
    public void A_span_that_does_not_exist_is_refused(string span)
    {
        string mert = Join(2, "Mert");
        Owner(RoomNet.Ban, new() { User = mert, Reason = "x", Span = span }, out var error);
        Assert.NotNull(error);
        Assert.Empty(_room.Bans);
    }

    [Fact]
    public void Only_the_owner_or_the_one_who_banned_lifts_a_ban()
    {
        Join(1, "Ada", "yonetici"); Join(2, "Can", "yonetici");
        string mert = Join(3, "Mert"), ece = Join(4, "Ece");
        Allow("room.ban");
        Ask(1, RoomNet.Ban, new() { User = mert, Reason = "x", Span = "day" });
        Owner(RoomNet.Ban, new() { User = ece, Reason = "x", Span = "day" }, out _);
        string byAda = _room.BanOf(mert, null)!.Id, byOwner = _room.BanOf(ece, null)!.Id;
        Assert.Equal(RoomNet.NotYourBan, Error(Ask(2, RoomNet.Unban, new() { Ban = byAda })));
        Assert.Equal(RoomNet.NotYourBan, Error(Ask(1, RoomNet.Unban, new() { Ban = byOwner })));
        var lists = Events(Later(1), RoomNet.Bans);
        Assert.Equal(new[] { true, false }, Read<BansPage>(lists.Single(l => l.Conn == 1).Data).Items.OrderBy(b => b.Name).Select(b => b.MayLift).Reverse());
        Assert.True(Result(Ask(1, RoomNet.Unban, new() { Ban = byAda })).Ok);
        Owner(RoomNet.Unban, new() { Ban = byOwner }, out var error);
        Assert.Null(error);
        Assert.Empty(_room.Bans);
        Assert.Equal("Ece yasağı kaldırıldı", _room.Audit[0].Text);
    }

    [Fact]
    public void A_banned_user_cannot_be_deleted_from_the_list()
    {
        string mert = Join(2, "Mert");
        Owner(RoomNet.Ban, new() { User = mert, Reason = "x", Span = "day" }, out _);
        _host.OnDisconnected(2);
        Assert.Equal(new LogLine(RoomNet.LiftFirst), Assert.Single(_host.ForgetUser(mert)));
        Assert.Single(_host.Users);
        _utc = _utc.AddDays(2);
        Assert.Contains(_host.ForgetUser(mert), c => c is UsersChanged);
    }

    // ---- announcements and limits ----

    [Fact]
    public void An_announcement_reaches_everybody_with_its_writer_and_the_owner()
    {
        Join(1, "Ada", "yonetici"); Join(2, "Mert"); Join(3, "Eski", old: true);
        Allow("room.announce");
        var cmds = Ask(1, RoomNet.Announce, new() { Text = " Gelin\u2028hadi " });
        Assert.Equal(new[] { 1, 2 }, Events(cmds, RoomNet.Notice).Select(e => e.Conn));
        Assert.Contains("Gelin hadi", Assert.Single(cmds.OfType<LocalEvent>()).Event.Data);
        Assert.Equal("Duyuru: Gelin hadi", _room.Audit[0].Text);
        Assert.Equal(RoomNet.WaitToAnnounce, Error(Ask(1, RoomNet.Announce, new() { Text = "yine" })));
        _now += 30;
        Assert.True(Result(Ask(1, RoomNet.Announce, new() { Text = "yine" })).Ok);
        for (int i = 0; i < 3; i++)
        {
            var own = Owner(RoomNet.Announce, new() { Text = "sahip" }, out var error);
            Assert.Equal(new[] { 1, 2 }, Events(own, RoomNet.Notice).Select(e => e.Conn));
            Assert.Contains("sahip", Assert.Single(own.OfType<LocalEvent>()).Event.Data);
            Assert.Null(error);
        }
    }

    [Fact]
    public void A_guest_gets_five_actions_in_ten_seconds_even_when_reconnecting()
    {
        Join(1, "Ada", "yonetici", key: null);
        string mert = Join(2, "Mert");
        for (int i = 0; i < 5; i++) Assert.True(Result(Ask(1, RoomNet.Warn, new() { User = mert, Reason = "x" })).Ok);
        Assert.Equal(RoomNet.TooFast, Error(Ask(1, RoomNet.Warn, new() { User = mert, Reason = "x" })));
        _host.OnDisconnected(1);
        Join(1, "Ada", "yonetici", key: "secret-key-1");
        Assert.Equal(RoomNet.TooFast, Error(Ask(1, RoomNet.Warn, new() { User = mert, Reason = "x" })));
        _now += 10;
        Assert.True(Result(Ask(1, RoomNet.Warn, new() { User = mert, Reason = "x" })).Ok);
        for (int i = 0; i < 9; i++) { Owner(RoomNet.Warn, new() { User = mert, Reason = "x" }, out var error); Assert.Null(error); }
    }

    [Theory]
    [InlineData("null")] [InlineData("{broken")] [InlineData("[]")] [InlineData("{\"User\":null}")]
    public void Nonsense_is_refused(string data)
    {
        Join(1, "Ada", "yonetici");
        var cmds = _host.OnMessage(1, new NetMessage(Dir.ToServer, MsgType.Action, 1, Json.Write(new ActionBody
            { ActId = 1, Module = RoomNet.Id, Name = RoomNet.Kick, Data = data })), false, _now);
        Assert.False(Result(cmds).Ok);
    }

    // ---- lists ----

    [Fact]
    public void The_lists_carry_nothing_secret_and_only_go_where_they_may()
    {
        string ada = Join(1, "Ada", "yonetici");
        string mert = Join(2, "Mert", account: Steam1);
        Allow("room.ban");
        _room.SetNote(mert, "gizli not");
        Owner(RoomNet.Warn, new() { User = mert, Reason = "x" }, out _);
        Owner(RoomNet.Ban, new() { User = mert, Reason = "y", Span = "day" }, out _);
        var cmds = Later(1);
        var people = Assert.Single(Events(cmds, RoomNet.People));
        var bans = Assert.Single(Events(cmds, RoomNet.Bans));
        Assert.Equal((1, 1), (people.Conn, bans.Conn));
        foreach (string text in new[] { people.Data, bans.Data })
        {
            Assert.DoesNotContain("secret-key", text);
            Assert.DoesNotContain("7656119", text);
            Assert.DoesNotContain("gizli", text);
        }
        var page = Read<PeoplePage>(people.Data);
        Assert.Equal(("Yaman", ada), (page.Owner, page.You));
        var m = page.Items.Single(p => p.Id == mert);
        Assert.Equal((1, false, true, false), (m.Warnings, m.LastSeen, m.Steam, m.Old));
        Assert.Contains(page.Items, p => p.Id == ada && p.Online);
        Allow("room.ban", false);
        Assert.Empty(Events(Later(20), RoomNet.Bans));
    }

    [Fact]
    public void Long_lists_come_in_pages()
    {
        Join(1, "Ada", "yonetici");
        for (int i = 2; i <= 20; i++) Join(i, "oyuncu" + i);
        var pages = Events(Later(1), RoomNet.People).Select(e => Read<PeoplePage>(e.Data)).ToList();
        Assert.Equal(new[] { 0, 1, 2 }, pages.Select(p => p.Page));
        Assert.All(pages, p => Assert.Equal(3, p.Pages));
        Assert.Equal(20, pages.SelectMany(p => p.Items).Select(p => p.Id).Distinct().Count());
    }

    // ---- the log and the time ----

    [Fact]
    public void Settings_roles_and_rights_are_written_down_with_their_author()
    {
        string ada = Join(1, "Ada", "yonetici");
        _host.SetByHost(SlotNet.Key, SlotNet.Encode(100, 1000000));
        _host.OnMessage(1, new NetMessage(Dir.ToServer, MsgType.Request, 1, Json.Write(new RequestBody
            { ReqId = 1, Key = SlotNet.Key, Value = SlotNet.Encode(100, 500000) })), false, _now);
        Allow("room.ban");
        _host.AssignRole(ada, "oyuncu");
        Assert.Equal(new[]
        {
            ("Yaman", "Ada artık Oyuncu"), ("Yaman", "Yönetici: Yasaklama açıldı"), ("Ada", "Slot bahisleri 100 $ – 500.000 $"),
            ("Yaman", "Slot bahisleri 100 $ – 1.000.000 $"), ("Yaman", "Ada artık Yönetici"),
        }, _room.Audit.Select(a => (a.By, a.Text)));
        Assert.Equal(AuditKind.Settings, _room.Audit[2].Kind);
        Assert.Equal(AuditKind.People, _room.Audit[0].Kind);
        _host.SetByHost(SlotNet.Key, SlotNet.Encode(100, 500000));
        Assert.Equal(5, _room.Audit.Count);
    }

    [Fact]
    public void Time_is_counted_every_minute_and_at_the_end()
    {
        string mert = Join(2, "Mert");
        _utc = _utc.AddSeconds(61); Later(61);
        Assert.Equal(61, _room.RecordOf(mert).Seconds);
        _utc = _utc.AddSeconds(9); _host.OnDisconnected(2);
        Assert.Equal(70, _room.RecordOf(mert).Seconds);
    }

    [Fact]
    public void A_reused_number_ends_the_visit_of_the_one_before()
    {
        string mert = Join(2, "Mert");
        Owner(RoomNet.Kick, new() { User = mert }, out _);
        _host.OnConnected(2, _now);
        _utc = _utc.AddSeconds(100); Later(61);
        Assert.Equal(0, _room.RecordOf(mert).Seconds);
    }

    [Fact]
    public void A_manager_cannot_reach_an_equal_through_an_old_record_of_the_same_account()
    {
        string manager = Join(1, "ada", "yonetici", account: Steam1), equal = Join(2, "berk", "yonetici", account: Steam2);
        string old = Join(3, "berk", account: Steam2), own = Join(4, "ada", account: Steam1);
        Allow(ScheduleAccess.Ban);
        Assert.Equal(RoomNet.TooHigh, Error(Ask(1, RoomNet.Ban, new() { User = old, Reason = "x", Span = "hour" })));
        Assert.Equal(RoomNet.TooHigh, Error(Ask(1, RoomNet.Ban, new() { User = own, Reason = "x", Span = "hour" })));
        Assert.Empty(_room.Bans);
        Owner(RoomNet.Ban, new() { User = old, Reason = "x", Span = "hour" }, out var error);
        Assert.Null(error);
    }

    [Fact]
    public void Somebody_known_from_before_the_records_has_no_dates_until_the_next_visit()
    {
        string id = _access.SignIn(null, "eski").Id;
        Assert.Equal(default, _host.People().Single().FirstUtc);
        Assert.Equal(default, _host.People().Single().LastUtc);
        Owner(RoomNet.Warn, new() { User = id, Reason = "x" }, out _);
        Assert.Equal(default, _host.People().Single().FirstUtc);
        _room.Arrived(id);
        Assert.Equal(_utc, _host.People().Single().FirstUtc);
    }

    [Fact]
    public void A_name_from_the_guests_own_message_is_cut()
    {
        _host.OnConnected(1, _now);
        _host.OnPlayerSpawned(1, "Player", _now);
        SayHello(1, new string('a', 50000) + "\n");
        Assert.Equal(64, _host.Guests.Single().Name.Length);
    }

    [Fact]
    public void The_question_about_somebody_waiting_does_not_hit_the_next_one_with_that_number()
    {
        _host.OnConnected(3, _now); _host.OnPlayerSpawned(3, "biri", _now);
        long serial = _host.Guests.Single().Serial;
        _host.OnDisconnected(3);
        _host.OnConnected(3, _now); _host.OnPlayerSpawned(3, "başkası", _now);
        Assert.Empty(_host.KickPending(3, _now, serial));
        Assert.NotEmpty(_host.KickPending(3, _now, _host.Guests.Single().Serial));
    }

    [Fact]
    public void The_list_says_who_came_with_the_code()
    {
        Join(1, "ada");
        _host.OnConnected(2, _now, true); _host.OnPlayerSpawned(2, "berk", _now);
        SayHello(2, "berk", gate: true, password: "pw");
        Assert.Equal(new[] { false, true }, _host.People().Select(p => p.Code));
    }
}
