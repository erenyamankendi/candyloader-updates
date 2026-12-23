using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public sealed class PanelTabsTests
{
    [Fact]
    public void Own_game_opens_the_admin_panel() =>
        Assert.Equal(new[] { PanelTab.Slot, PanelTab.Multiplayer, PanelTab.Plinko, PanelTab.Users }, PanelTabs.For(false, _ => false));

    [Fact]
    public void Guest_gets_the_players_screen_plus_only_the_settings_opened_for_them()
    {
        Assert.Equal(new[] { PanelTab.Player }, PanelTabs.For(true, _ => false));
        Assert.Equal(new[] { PanelTab.Player }, PanelTabs.For(true, f => f == PlinkoNet.FeaturePlay));
        Assert.Equal(new[] { PanelTab.Player, PanelTab.Slot }, PanelTabs.For(true, f => f == SlotNet.FeatureEditBets));
        foreach (var feature in new[] { PlinkoNet.FeatureEditLimits, PlinkoNet.FeatureEditOdds, PlinkoNet.FeatureEditKiosk })
            Assert.Equal(new[] { PanelTab.Player, PanelTab.Plinko }, PanelTabs.For(true, f => f == feature));
        Assert.Equal(new[] { PanelTab.Player, PanelTab.Slot, PanelTab.Plinko }, PanelTabs.For(true, _ => true));
    }

    [Fact]
    public void Player_reads_their_permissions_in_words()
    {
        Assert.Equal("İzinlerin: Plinko oynama", PanelText.Permissions(f => f == PlinkoNet.FeaturePlay));
        Assert.Equal("Şu an açık bir iznin yok.", PanelText.Permissions(_ => false));
    }
}
