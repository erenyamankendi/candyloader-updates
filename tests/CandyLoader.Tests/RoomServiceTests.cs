using CandyLoader.Access.Application;
using CandyLoader.Access.Domain;
using CandyLoader.Access.Infrastructure;
using Xunit;

namespace CandyLoader.Tests;

internal sealed class MemoryRoomStore : IRoomStore
{
    public RoomData? Data;
    public readonly List<AuditEntry> Lines = new();
    public bool Broken, ReadOnly;
    public string? Loss { get; set; }
    bool IRoomStore.ReadOnly => ReadOnly;
    public RoomData? Load() => Data;
    public void Save(RoomData data) { if (Broken) throw new IOException("locked"); Data = data; }
    public IReadOnlyList<AuditEntry> LoadAudit() => Lines.ToList();
    public void AppendAudit(IReadOnlyList<AuditEntry> entries) { if (Broken) throw new IOException("locked"); Lines.AddRange(entries); }
}

public sealed class RoomServiceTests : IDisposable
{
    private const string Steam = "steam:76561198000000001";
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CandyRoomTests-" + Guid.NewGuid().ToString("N"))).FullName;
    private string RoomPath => Path.Combine(_dir, "room.json");
    private string AuditPath => Path.Combine(_dir, "audit.jsonl");
    private readonly List<string> _warnings = new();
    private readonly MemoryRoomStore _memory = new();
    private DateTime _now = new(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc);
    private int _ids;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private RoomService New(IRoomStore? store = null) => new(store ?? _memory, () => _now, () => "id" + ++_ids);
    private JsonRoomStore Files() => new(RoomPath, AuditPath, _warnings.Add);

    [Fact]
    public void An_hour_is_an_hour()
    {
        var room = New();
        Assert.NotNull(room.BanUser("u1", "kaan", "sebep", BanSpan.Hour, "", "Yaman", null));
        _now = _now.AddMinutes(59);
        Assert.NotNull(room.BanOf("u1", null));
        _now = _now.AddMinutes(2);
        Assert.Null(room.BanOf("u1", null));
        Assert.Empty(room.Bans);
    }

    [Fact]
    public void The_account_is_recognised_under_a_new_key()
    {
        var room = New();
        room.BanUser("u1", "kaan", "sebep", BanSpan.Forever, "", "Yaman", Steam);
        Assert.NotNull(room.BanOf("u2", Steam));
        Assert.NotNull(room.BanOf(null, Steam));
        Assert.Null(room.BanOf("u2", "steam:76561198000000002"));
    }

    [Fact]
    public void No_account_never_matches_no_account()
    {
        var room = New();
        room.BanUser("u1", "kaan", "sebep", BanSpan.Forever, "", "Yaman", null);
        Assert.Null(room.BanOf("u2", null));
        Assert.Null(room.BanOf(null, null));
        Assert.Null(room.BanOf("", ""));
    }

    [Fact]
    public void Banned_once_and_not_forgotten_while_banned()
    {
        var room = New();
        room.Arrived("u1");
        var ban = room.BanUser("u1", "kaan", "sebep", BanSpan.Day, "", "Yaman", null)!;
        Assert.Null(room.BanUser("u1", "kaan", "yine", BanSpan.Hour, "", "Yaman", null));
        Assert.False(room.Forget("u1"));
        Assert.True(room.Lift(ban.Id));
        Assert.False(room.Lift(ban.Id));
        Assert.True(room.Forget("u1"));
    }

    [Fact]
    public void Time_is_counted_and_a_clock_set_back_takes_nothing()
    {
        var room = New();
        room.Arrived("u1");
        _now = _now.AddMinutes(1); room.CountTime();
        _now = _now.AddSeconds(30); room.CountTime();
        Assert.Equal(90, room.RecordOf("u1").Seconds);
        room.BanUser("u2", "x", "s", BanSpan.Hour, "", "Yaman", null);
        _now = _now.AddHours(-2); room.CountTime();
        Assert.Equal(90, room.RecordOf("u1").Seconds);
        Assert.NotNull(room.BanOf("u2", null));
        _now = _now.AddSeconds(10); room.Left("u1");
        Assert.Equal(100, room.RecordOf("u1").Seconds);
        _now = _now.AddMinutes(5); room.CountTime();
        Assert.Equal(100, room.RecordOf("u1").Seconds);
    }

    [Fact]
    public void A_sleeping_computer_is_not_play_time()
    {
        var room = New();
        room.Arrived("u1");
        _now = _now.AddHours(9); room.CountTime();
        Assert.InRange(room.RecordOf("u1").Seconds, 0, 300);
    }

    [Fact]
    public void Two_connections_of_one_person_count_once()
    {
        var room = New();
        room.Arrived("u1"); room.Arrived("u1");
        _now = _now.AddMinutes(1); room.Left("u1");
        _now = _now.AddMinutes(1); room.Left("u1");
        Assert.Equal(120, room.RecordOf("u1").Seconds);
    }

    [Fact]
    public void Warnings_wait_until_they_are_seen()
    {
        var room = New();
        var first = room.Warn("u1", "bir", "Yaman");
        var second = room.Warn("u1", "iki", "Ada");
        Assert.Equal(first.Id, room.Unseen("u1")!.Id);
        Assert.False(room.Seen("u2", first.Id));
        Assert.True(room.Seen("u1", first.Id));
        Assert.False(room.Seen("u1", first.Id));
        Assert.Equal(second.Id, room.Unseen("u1")!.Id);
        Assert.True(room.Seen("u1", second.Id));
        Assert.Null(room.Unseen("u1"));
        Assert.Equal(2, room.RecordOf("u1").Warnings.Count);
    }

    [Fact]
    public void Asking_about_a_stranger_writes_nothing()
    {
        var room = New();
        Assert.Equal(0, room.RecordOf("u9").Seconds);
        Assert.Null(room.Unseen("u9"));
        Assert.False(room.Pending);
    }

    [Fact]
    public void Newest_audit_line_comes_first()
    {
        var room = New();
        room.Record("Yaman", AuditKind.People, "bir", "u1");
        room.Record("Ada", AuditKind.Settings, "iki");
        Assert.Equal(new[] { "iki", "bir" }, room.Audit.Select(a => a.Text));
    }

    [Fact]
    public void Failed_save_is_kept_and_retried()
    {
        var room = New();
        room.SetNote("u1", "not"); room.Record("Yaman", AuditKind.People, "bir");
        _memory.Broken = true;
        Assert.False(room.TrySave(0, out var failure));
        Assert.NotNull(failure);
        Assert.NotNull(room.Problem);
        Assert.False(room.Due(4)); Assert.True(room.Due(5));
        _memory.Broken = false;
        Assert.True(room.TrySave(5, out _));
        Assert.Null(room.Problem);
        Assert.Single(_memory.Lines);
        Assert.True(room.TrySave(6, out _));
        Assert.Single(_memory.Lines);
    }

    // ---- files ----

    [Fact]
    public void Everything_survives_a_restart()
    {
        var room = New(Files());
        room.Arrived("u1"); _now = _now.AddMinutes(1); room.CountTime();
        room.SetNote("u1", "Gece oynar, ışık açık");
        var w = room.Warn("u1", "Kaba konuşma", "Yaman"); room.Seen("u1", w.Id);
        room.BanUser("u2", "kaan", "sebep", BanSpan.Day, "", "Yaman", Steam);
        room.BanUser("u3", "mert", "sebep", BanSpan.Forever, "u1", "Ada", null);
        room.Record("Yaman", AuditKind.People, "kaan yasaklandı", "u2");
        Assert.True(room.TrySave(0, out _));

        var back = New(Files());
        var p = back.RecordOf("u1");
        Assert.Equal(60, p.Seconds); Assert.Equal("Gece oynar, ışık açık", p.Note);
        Assert.True(Assert.Single(p.Warnings).Seen);
        Assert.Equal(_now.AddMinutes(-1), p.FirstUtc);
        Assert.Equal(DateTimeKind.Utc, p.FirstUtc.Kind);
        Assert.Equal(_now.AddDays(1), back.BanOf("x", Steam)!.UntilUtc);
        Assert.Equal("u1", back.BanOf("u3", null)!.ById);
        Assert.Equal("kaan yasaklandı", Assert.Single(back.Audit).Text);
        Assert.False(back.Pending);
        Assert.Empty(_warnings);
    }

    [Theory]
    [InlineData("{broken")] [InlineData("")] [InlineData("{}")] [InlineData("null")] [InlineData("{\"People\":[]}")]
    public void A_damaged_file_is_kept_and_said_out_loud(string content)
    {
        File.WriteAllText(RoomPath, content);
        var room = New(Files());
        Assert.Contains("eski yasaklar geçerli değil", room.Problem);
        Assert.Equal(content, File.ReadAllText(RoomPath + ".bad"));
        room.SetNote("u1", "x");
        Assert.True(room.TrySave(0, out _));
        Assert.Contains("eski yasaklar geçerli değil", room.Problem);
    }

    [Fact]
    public void A_locked_file_stops_the_start()
    {
        var room = New(Files()); room.SetNote("u1", "x"); room.TrySave(0, out _);
        string before = File.ReadAllText(RoomPath);
        using (File.Open(RoomPath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => New(Files()));
        Assert.Equal(before, File.ReadAllText(RoomPath));
    }

    [Fact]
    public void The_log_is_cut_at_a_thousand_lines()
    {
        var room = New(Files());
        for (int i = 1; i <= 1000; i++) room.Record("Yaman", AuditKind.People, "satır " + i);
        room.TrySave(0, out _);
        Assert.Equal(1000, File.ReadAllLines(AuditPath).Length);
        room.Record("Yaman", AuditKind.People, "satır 1001");
        room.TrySave(1, out _);
        Assert.Equal(801, File.ReadAllLines(AuditPath).Length);
        var back = New(Files());
        Assert.Equal(801, back.Audit.Count);
        Assert.Equal("satır 1001", back.Audit[0].Text);
    }

    [Fact]
    public void A_half_written_log_line_costs_only_itself()
    {
        var room = New(Files());
        room.Record("Yaman", AuditKind.People, "bir"); room.TrySave(0, out _);
        File.AppendAllText(AuditPath, "{\"At\":\"2026-");
        room.Record("Yaman", AuditKind.People, "iki"); room.TrySave(1, out _);
        Assert.Equal(new[] { "iki", "bir" }, New(Files()).Audit.Select(a => a.Text));
    }

    [Fact]
    public void A_locked_log_does_not_lose_or_double_lines()
    {
        var room = New(Files());
        room.Record("Yaman", AuditKind.People, "bir"); room.TrySave(0, out _);
        room.Record("Yaman", AuditKind.People, "iki"); room.SetNote("u1", "n");
        using (File.Open(AuditPath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(room.TrySave(1, out _));
        Assert.True(room.TrySave(10, out _));
        Assert.Equal(2, File.ReadAllLines(AuditPath).Length);
    }

    [Fact]
    public void Lost_bans_are_told_in_every_session_until_confirmed()
    {
        File.WriteAllText(RoomPath, "{broken");
        using (File.Open(AuditPath, FileMode.Create, FileAccess.Write, FileShare.None))
            Assert.ThrowsAny<IOException>(() => New(Files())); // the damaged file is set aside by now
        var first = New(Files());
        Assert.NotNull(first.Loss);
        first.SetNote("u1", "x"); Assert.True(first.TrySave(0, out _));
        var second = New(Files());
        Assert.Equal(first.Loss, second.Loss);
        Assert.Equal("x", second.RecordOf("u1").Note);
        second.ConfirmLoss();
        Assert.Null(second.Problem);
        Assert.Null(New(Files()).Loss);
        Assert.DoesNotContain(_warnings, w => w.Contains("uyarısı"));
    }

    [Fact]
    public void A_lost_users_file_matters_only_for_bans_without_an_account()
    {
        var room = New();
        room.BanUser("u1", "kaan", "sebep", BanSpan.Forever, "", "Yaman", Steam);
        room.UsersLost();
        Assert.Null(room.Loss);
        room.BanUser("u2", "ece", "sebep", BanSpan.Forever, "", "Yaman", null);
        room.UsersLost();
        Assert.NotNull(room.Problem);
        File.WriteAllText(RoomPath, "{broken");
        var users = new JsonUserStore(RoomPath, _warnings.Add);
        Assert.Null(users.Load());
        Assert.True(users.Lost);
    }

    [Fact]
    public void Nobody_stays_after_the_session_even_when_nothing_can_be_saved()
    {
        var room = New();
        room.Arrived("u1"); room.Arrived("u1");
        _memory.Broken = true;
        _now = _now.AddSeconds(30);
        room.EndVisits();
        Assert.False(room.TrySave(0, out _));
        _now = _now.AddSeconds(60);
        room.CountTime();
        Assert.Equal(30, room.RecordOf("u1").Seconds);
    }
}
