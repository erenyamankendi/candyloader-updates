using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Net;
using Xunit;

namespace CandyLoader.Tests;

public sealed class WorldSaveTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "CandyLoaderTests-" + Guid.NewGuid().ToString("N"))).FullName;
    private string FilePath => Path.Combine(_dir, "world.json");

    [Fact]
    public void Locked_file_keeps_old_contents_and_retry_saves_latest_values_and_roles()
    {
        var state = new WorldState();
        var members = new MemberRegistry();
        members.Admit(null, "Test", "", () => "local-test");
        var writer = new WorldSave(FilePath, state, members);
        state.Set(SlotNet.Key, SlotNet.Encode(5, 100));
        Assert.True(writer.TryWrite(0, out _));
        var old = File.ReadAllText(FilePath);
        if (OperatingSystem.IsWindows())
        {
            using (File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                FailWhileLocked();
        }
        else
        {
            // POSIX can replace an open file. Force the same failure at rename.
            File.Move(FilePath, FilePath + ".old");
            Directory.CreateDirectory(FilePath);
            FailWhileLocked();
            Directory.Delete(FilePath);
            File.Move(FilePath + ".old", FilePath);
        }
        Assert.Equal(old, File.ReadAllText(FilePath));
        Assert.Empty(Directory.EnumerateFiles(_dir, "*.tmp"));
        Assert.False(writer.Due(5.99));
        Assert.True(writer.Due(6));
        members.TrySetRole("local-test", Role.Manager);
        state.Set(SlotNet.Key, SlotNet.Encode(100, 500000));
        Assert.True(writer.TryWrite(6, out var failure));
        Assert.Null(failure);
        Assert.Null(writer.Warning);
        Assert.False(writer.Due(100));
        Assert.True(WorldFile.TryDeserialize(File.ReadAllText(FilePath), out var saved, out var roles));
        Assert.Equal(SlotNet.Encode(100, 500000), saved.Get(SlotNet.Key)!.Value);
        Assert.Equal(Role.Manager, roles.RoleOf("local-test"));

        void FailWhileLocked()
        {
            state.Set(SlotNet.Key, SlotNet.Encode(100, 50000));
            Assert.False(writer.TryWrite(1, out var error));
            Assert.NotNull(error);
            Assert.True(writer.Pending);
            Assert.Contains("kaydedilemedi", writer.Warning);
        }
    }

    [Fact]
    public void Damaged_file_without_backup_is_never_overwritten()
    {
        var writer = new WorldSave(null, new WorldState(), new MemberRegistry());
        Assert.False(writer.TryWrite(0, out _));
        Assert.True(writer.Pending);
        Assert.Contains("yalnızca bu oturumda", writer.Warning);
        Assert.False(writer.Due(100000));
        Assert.False(writer.TryWrite(100000, out _));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_dir));
    }

    [Fact]
    public void Closing_can_flush_before_retry_and_does_not_reuse_an_old_temp_file()
    {
        File.WriteAllText(FilePath + ".tmp", "existing");
        var state = new WorldState();
        state.Set(PlinkoNet.KioskKey, PlinkoNet.NoKiosk);
        var writer = new WorldSave(FilePath, state, new MemberRegistry());
        Directory.CreateDirectory(FilePath);
        Assert.False(writer.TryWrite(3, out _));
        Directory.Delete(FilePath);
        Assert.False(writer.Due(4));
        Assert.True(writer.TryWrite(4, out _));
        Assert.Equal("existing", File.ReadAllText(FilePath + ".tmp"));
        Assert.True(WorldFile.TryDeserialize(File.ReadAllText(FilePath), out var saved, out _));
        Assert.Equal(PlinkoNet.NoKiosk, saved.Get(PlinkoNet.KioskKey)!.Value);
    }

    [Fact]
    public void The_panel_does_not_announce_success_for_unsaved_changes()
    {
        foreach (var status in new[] { PanelText.ApplyStatus(SlotChange.SessionOnly, null),
                                       PanelText.ResetStatus(SlotChange.SessionOnly, null) })
        {
            Assert.True(status.IsError);
            Assert.DoesNotContain("Kaydedildi", status.Text);
        }
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
