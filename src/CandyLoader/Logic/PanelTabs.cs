#nullable enable
using System;
using System.Collections.Generic;

namespace CandyLoader.Logic;

public enum PanelTab { Slot, Multiplayer, Plinko, Users, Player }

/// <summary>Which screen F8 opens. No game references.</summary>
public static class PanelTabs
{
    private static readonly PanelTab[] Admin = { PanelTab.Slot, PanelTab.Multiplayer, PanelTab.Plinko, PanelTab.Users };

    /// <summary>
    /// In one's own game (main menu included) everybody is the admin. In somebody else's game F8 opens the player's
    /// screen, plus the tab of each setting the host lets this player change.
    /// </summary>
    public static IReadOnlyList<PanelTab> For(bool guest, Func<string, bool> can)
    {
        if (!guest) return Admin;
        var tabs = new List<PanelTab> { PanelTab.Player };
        if (can(SlotNet.FeatureEditBets)) tabs.Add(PanelTab.Slot);
        if (can(PlinkoNet.FeatureEditLimits) || can(PlinkoNet.FeatureEditOdds) || can(PlinkoNet.FeatureEditKiosk))
            tabs.Add(PanelTab.Plinko);
        return tabs;
    }

    public static string Title(PanelTab tab) => tab switch
    {
        PanelTab.Slot => "Slot",
        PanelTab.Multiplayer => "Çok oyunculu",
        PanelTab.Plinko => "Plinko",
        PanelTab.Users => "Kullanıcılar",
        _ => "Oyuncu",
    };
}
