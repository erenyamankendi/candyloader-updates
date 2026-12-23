using CandyLoader.Logic.Net;
using CandyLoader.Net;
using Xunit;

namespace CandyLoader.Tests;

public sealed class WorldRecoveryTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "CandyRecovery-" + Guid.NewGuid().ToString("N"))).FullName;
    private string Main => Path.Combine(_dir, "world.json");
    private string Pending => Main + ".pending";
    private const string Key = "local-test";
    private readonly List<string> _warnings = new();

    private WorldSave Open() => WorldSave.Open(Main, _warnings.Add);
    private WorldSave Seed()
    {
        var host = Open();
        host.State.Set("limit","100");
        host.Members.Admit(null, "Local", "", () => Key);
        Assert.True(host.TryWrite(0, out _));
        return host;
    }

    // Simulate an exclusive lock through the last call before the host discards its session.
    private void LeaveRecovery(bool onlyRole = false)
    {
        var host = Seed();
        using var locked = File.Open(Main, FileMode.Open, FileAccess.Read, FileShare.None);
        if (!onlyRole) host.State.Set("limit","2500");
        host.Members.TrySetRole(Key, Role.Manager);
        Assert.False(host.TryWrite(1, out _));
        Assert.True(host.RecoveryAvailable);
        if (!onlyRole) host.State.Set("limit","500000");
        Assert.False(host.TryWrite(6.1, out _));
        Assert.False(host.TryWrite(6.3, out _));
        Assert.True(host.Pending);
        Assert.True(host.RecoveryAvailable);
        Assert.Contains("Kurtarma kopyası var", host.Warning);
        Assert.True(File.Exists(Pending));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reopen_after_locked_shutdown_recovers_newest_revision_and_members_once(bool onlyRole)
    {
        LeaveRecovery(onlyRole);
        var old = File.ReadAllText(Main);
        var reopened = Open();
        Assert.Equal(old, File.ReadAllText(Main)); // caller still has to commit
        Assert.Equal(onlyRole ? "100" : "500000", reopened.State.Get("limit")!.Value);
        Assert.Equal(Role.Manager, reopened.Members.RoleOf(Key)); // history only
        Assert.True(reopened.TryWrite(0, out _));
        Assert.False(reopened.Pending);
        Assert.False(File.Exists(Pending));
        var again = Open();
        Assert.Equal(onlyRole ? "100" : "500000", again.State.Get("limit")!.Value);
        Assert.Equal(Role.Manager, again.Members.RoleOf(Key));
        Assert.Empty(_warnings);
    }

    [Fact]
    public void Lock_on_reopen_does_not_consume_recovery_or_seed_blank_world()
    {
        LeaveRecovery();
        var saved = File.ReadAllBytes(Pending);
        using (File.Open(Main, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => Open());
        Assert.Equal(saved, File.ReadAllBytes(Pending));
        using (File.Open(Pending, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => Open());
        Assert.Equal(saved, File.ReadAllBytes(Pending));
        Assert.Equal("500000", Open().State.Get("limit")!.Value);
    }

    [Fact]
    public void Successful_in_session_retry_removes_sidecar_even_if_setting_was_reverted()
    {
        var host = Seed();
        using (File.Open(Main, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            host.Members.TrySetRole(Key, Role.Manager);
            Assert.False(host.TryWrite(1, out _));
            Assert.True(File.Exists(Pending));
        }
        host.Members.TrySetRole(Key, Role.Player);
        Assert.True(host.TryWrite(6, out _));
        Assert.False(File.Exists(Pending));
        Assert.Equal(Role.Player, Open().Members.RoleOf(Key));
    }

    [Fact]
    public void Interrupted_cleanup_after_commit_is_idempotent()
    {
        LeaveRecovery();
        byte[] journal = File.ReadAllBytes(Pending);
        Assert.True(Open().TryWrite(0, out _));
        byte[] correct = File.ReadAllBytes(Main);
        File.WriteAllBytes(Pending, journal); // commit succeeded just before the prior process ended
        var next = Open();
        Assert.True(next.TryWrite(1, out _));
        Assert.False(File.Exists(Pending));
        Assert.Equal(correct, File.ReadAllBytes(Main));
        Assert.Empty(_warnings);
    }

    [Theory]
    [InlineData("truncated")]
    [InlineData("modified")]
    [InlineData("changed-base")]
    [InlineData("deleted-base")]
    [InlineData("other-slot")]
    public void Unrelated_or_damaged_recovery_is_preserved_without_replaying(string cause)
    {
        LeaveRecovery();
        switch (cause)
        {
            case "truncated": File.WriteAllText(Pending, "{"); break;
            case "modified":
                string before = File.ReadAllText(Pending);
                string after = before.Replace("500000", "800000");
                Assert.NotEqual(before, after);
                File.WriteAllText(Pending, after);
                break;
            case "changed-base":
                var other = new WorldState();
                other.Set("limit", "77");
                File.WriteAllText(Main, WorldFile.Serialize(other, new MemberRegistry()));
                break;
            case "deleted-base": File.Delete(Main); break;
        }
        string target = Main;
        if (cause == "other-slot")
        {
            target = Path.Combine(_dir, "different.json");
            File.Copy(Main, target);
            File.Copy(Pending, target + ".pending");
        }
        string? old = WorldDisk.Read(target);
        byte[] journal = File.ReadAllBytes(target + ".pending");
        var opened = WorldSave.Open(target, _warnings.Add);
        Assert.Equal(old, WorldDisk.Read(target));
        Assert.Equal(cause switch { "deleted-base" => null, "changed-base" => "77", _ => "100" },
            opened.State.Get("limit")?.Value);
        Assert.Equal(Role.Player, opened.Members.RoleOf(Key));
        Assert.Equal(journal, File.ReadAllBytes(Assert.Single(Directory.GetFiles(_dir, "*.conflict"))));
        Assert.DoesNotContain(Key, Assert.Single(_warnings));
        Assert.False(File.Exists(target + ".pending"));
    }

    [Fact]
    public void Both_paths_unavailable_never_reports_a_recoverable_save()
    {
        var host = Seed();
        var original = File.ReadAllBytes(Main);
        Directory.CreateDirectory(Pending);
        using (File.Open(Main, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            host.State.Set("limit", "500000");
            Assert.False(host.TryWrite(2, out var errors));
            Assert.IsType<AggregateException>(errors);
            Assert.False(host.RecoveryAvailable);
            Assert.Contains("yazılamadı", host.Warning);
            Assert.True(host.Pending);
        }
        Assert.Equal(original, File.ReadAllBytes(Main));
        Directory.Delete(Pending);
        Assert.True(host.TryWrite(7, out _));
        Assert.Equal("500000", Open().State.Get("limit")!.Value);
    }

    [Fact]
    public void First_write_failure_is_recoverable_when_primary_never_existed()
    {
        var host = Open();
        host.State.Set("limit","42");
        Directory.CreateDirectory(Main);
        Assert.False(host.TryWrite(0, out _));
        Assert.True(host.RecoveryAvailable);
        Directory.Delete(Main);
        var next = Open();
        Assert.Equal("42", next.State.Get("limit")!.Value);
        Assert.True(next.TryWrite(2, out _));
        Assert.False(File.Exists(Pending));
        Assert.Equal("42", Open().State.Get("limit")!.Value);
    }

    [Fact]
    public void An_external_change_during_retry_is_not_overwritten()
    {
        var host = Seed();
        var other = new WorldState();
        other.Set("limit", "99");
        File.WriteAllText(Main, WorldFile.Serialize(other, new MemberRegistry()));
        host.State.Set("limit", "500000");
        Assert.False(host.TryWrite(5, out _));
        Assert.Equal("99", Open().State.Get("limit")!.Value);
        Assert.Single(Directory.GetFiles(_dir, "*.conflict"));
    }

    [Fact]
    public void Corrupt_primary_is_preserved_and_its_recovery_does_not_take_over()
    {
        LeaveRecovery();
        File.WriteAllText(Main, "{broken");
        var opened = Open();
        Assert.Empty(opened.Members.All);
        Assert.Empty(opened.State.Snapshot());
        Assert.Equal("{broken", File.ReadAllText(Main + ".bad"));
        Assert.Single(Directory.GetFiles(_dir, "*.conflict"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
