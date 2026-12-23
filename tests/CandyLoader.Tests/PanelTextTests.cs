using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

public class PanelTextTests
{
    [Theory]
    [InlineData(true, false, ClientPhase.Idle, MultiplayerView.Host)]
    [InlineData(true, true, ClientPhase.Joined, MultiplayerView.Host)]
    [InlineData(false, false, ClientPhase.Idle, MultiplayerView.Menu)]
    [InlineData(false, true, ClientPhase.Joined, MultiplayerView.GuestJoined)]
    [InlineData(false, true, ClientPhase.WaitingForHi, MultiplayerView.GuestConnecting)]
    [InlineData(false, true, ClientPhase.Idle, MultiplayerView.GuestConnecting)]
    [InlineData(false, true, ClientPhase.VanillaHost, MultiplayerView.GuestVanilla)]
    [InlineData(false, true, ClientPhase.Rejected, MultiplayerView.GuestRejected)]
    public void View_follows_session_and_phase(bool host, bool client, ClientPhase phase, MultiplayerView expected) =>
        Assert.Equal(expected, PanelText.ViewFor(host, client, phase));

    [Fact]
    public void Headers_use_the_exact_texts()
    {
        Assert.Equal("Kumarhane: yeniden · Sunucu açık · Çapraz oyun: KAPALI", PanelText.HostHeader("yeniden", false));
        Assert.Equal("Kumarhane: yeniden · Sunucu açık · Çapraz oyun: AÇIK", PanelText.HostHeader("yeniden", true));
        Assert.Equal("Kumarhane: ? · Sunucu açık · Çapraz oyun: KAPALI", PanelText.HostHeader(null, false));
        Assert.Equal("Rolün: Yönetici · Ayarlar sunucudan geliyor", PanelText.GuestHeader("Yönetici"));
        Assert.Equal("Rolün: Oyuncu · Ayarlar sunucudan geliyor", PanelText.GuestHeader("Oyuncu"));
    }

    [Fact]
    public void Player_rows_format_name_platform_role_and_ping()
    {
        Assert.Equal("● Ahmet (Steam)   Yönetici   42 ms", PanelText.PlayerRow("Ahmet", "Steam", "Yönetici", 42, true));
        Assert.Equal("● Sen (Xbox)   Admin   —", PanelText.PlayerRow("Sen", "Xbox", "Admin", 0, true, isSelf: true));
        Assert.Equal("● Ece   Oyuncu   —", PanelText.PlayerRow("Ece", "", "Oyuncu", 0, true));
        Assert.Equal("○ Can (Xbox)   bekliyor", PanelText.PlayerRow("Can", "Xbox", "Oyuncu", 0, false));
    }

    [Fact]
    public void Apply_status_is_success_only_when_something_was_applied()
    {
        Assert.False(PanelText.ApplyStatus(SlotChange.Applied, null).IsError);
        Assert.Equal("Kaydedildi.", PanelText.ApplyStatus(SlotChange.Applied, null).Text);
        var failed = PanelText.ApplyStatus(SlotChange.Failed, "Bunu değiştirme yetkin yok.");
        Assert.True(failed.IsError);
        Assert.Equal("Bunu değiştirme yetkin yok.", failed.Text);
        Assert.True(PanelText.ApplyStatus(SlotChange.Failed, null).IsError);
        Assert.NotEqual("Kaydedildi.", PanelText.ApplyStatus(SlotChange.Unchanged, null).Text);
        Assert.NotEqual("Kaydedildi.", PanelText.ApplyStatus(SlotChange.DefaultOnly, null).Text);
        Assert.True(PanelText.ResetStatus(SlotChange.Failed, "x").IsError);
        Assert.False(PanelText.ResetStatus(SlotChange.Applied, null).IsError);
    }

    [Fact]
    public void Preview_shows_the_game_list_while_it_is_in_force()
    {
        int[] game = { 5, 10, 25, 50, 100 };
        Assert.True(PanelText.IsGameList(new[] { 5, 10, 25, 50, 100 }, game));
        Assert.False(PanelText.IsGameList(new[] { 5, 10, 20, 50, 100 }, game));
        Assert.False(PanelText.IsGameList(new int[0], game));
        Assert.False(PanelText.IsGameList(game, null));
        Assert.Equal(game, PanelText.PreviewList(5, 100, true, game));
        Assert.Equal(new[] { 5, 10, 20, 50, 100 }, PanelText.PreviewList(5, 100, false, game));
        Assert.Equal(new[] { 5, 10, 20, 50, 100 }, PanelText.PreviewList(5, 100, true, null));
    }
}
