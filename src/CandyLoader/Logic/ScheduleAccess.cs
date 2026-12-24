#nullable enable
using CandyLoader.Access.Domain;

namespace CandyLoader.Logic;

/// <summary>
/// Schedule I's role-feature table: the only part of the user system that knows this game. A new role is one more
/// column here and a new feature one more row. Ids are stored in users.json and sent to guests; do not rename them.
/// </summary>
public static class ScheduleAccess
{
    public const string AdminRole = "admin";
    public const string ManagerRole = "yonetici";
    public const string PlayerRole = "oyuncu";

    public const string Warn = "room.warn", Kick = "room.kick", Ban = "room.ban", Announce = "room.announce";
    public const string GuideView = "guide.view", GuideGoal = "guide.goal.edit";

    public static readonly AccessCatalog Catalog = new(
        new RoleDefinition(AdminRole, "Admin"),
        new[]
        {
            new RoleDefinition(ManagerRole, "Yönetici", PlinkoNet.FeaturePlay, SlotNet.FeatureEditBets, Warn, Kick, GuideView, GuideGoal),
            new RoleDefinition(PlayerRole, "Oyuncu", PlinkoNet.FeaturePlay, GuideView),
        },
        PlayerRole,
        new[]
        {
            new Feature(PlinkoNet.FeaturePlay, "Plinko oynama"),
            new Feature(PlinkoNet.FeatureEditLimits, "Plinko bahis sınırları"),
            new Feature(PlinkoNet.FeatureEditOdds, "Plinko oranları"),
            new Feature(PlinkoNet.FeatureEditKiosk, "Plinko kabini koyma"),
            new Feature(SlotNet.FeatureEditBets, "Slot bahisleri"),
            new Feature(Warn, "Uyarma", OverOthers: true),
            new Feature(Kick, "Çıkarma", OverOthers: true),
            new Feature(Ban, "Yasaklama", OverOthers: true),
            new Feature(Announce, "Duyuru", OverOthers: true),
            new Feature(GuideView, "Rehberi görme"),
            new Feature(GuideGoal, "Ortak hedef koyma", Needs: GuideView),
        });
}
