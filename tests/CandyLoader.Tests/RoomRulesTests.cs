using CandyLoader.Access.Application;
using CandyLoader.Access.Domain;
using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class RoomRulesTests
{
    private static readonly AccessCatalog Catalog = ScheduleAccess.Catalog;

    [Theory]
    [InlineData("admin", "admin", false)] [InlineData("admin", "yonetici", true)] [InlineData("admin", "oyuncu", true)]
    [InlineData("yonetici", "admin", false)] [InlineData("yonetici", "yonetici", false)] [InlineData("yonetici", "oyuncu", true)]
    [InlineData("oyuncu", "admin", false)] [InlineData("oyuncu", "yonetici", false)] [InlineData("oyuncu", "oyuncu", false)]
    [InlineData("kral", "oyuncu", false)] [InlineData("yonetici", "kral", true)]
    public void Only_somebody_lower_can_be_touched(string actor, string target, bool may) =>
        Assert.Equal(may, RoomRules.MayTarget(Catalog, actor, target));

    [Fact]
    public void Spans_end_when_they_say()
    {
        var now = new DateTime(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now.AddHours(1), RoomRules.Until(BanSpan.Hour, now));
        Assert.Equal(now.AddDays(1), RoomRules.Until(BanSpan.Day, now));
        Assert.Null(RoomRules.Until(BanSpan.Forever, now));
    }

    [Theory]
    [InlineData("a\nb\u2028c", 60, "a b c")] [InlineData("  selam  ", 60, "selam")] [InlineData(null, 60, "")]
    [InlineData("abcdef", 3, "abc")] [InlineData("ab\u202Ecd", 60, "ab cd")] [InlineData("\t\n", 60, "")]
    public void Texts_are_cleaned(string? text, int max, string clean) => Assert.Equal(clean, RoomRules.Clean(text, max));

    [Fact]
    public void Cutting_never_leaves_half_a_character() => Assert.Equal("ab", RoomRules.Clean("ab😀", 3));

    [Theory]
    [InlineData("76561198000000001", true)] [InlineData("7656119800000000", false)] [InlineData("192.168.1.20", false)]
    [InlineData("", false)] [InlineData(null, false)] [InlineData("12345678901234567", false)] [InlineData("7656119800000000x", false)]
    [InlineData("76561198٠٠٠٠٠٠٠٠١", false)]
    public void Steam_ids_are_told_from_addresses(string? text, bool yes) => Assert.Equal(yes, RoomRules.IsSteamId(text));

    [Fact]
    public void Room_rights_start_as_agreed_and_players_never_get_them()
    {
        var access = TestAccess.New();
        Assert.True(access.RoleAllows("yonetici", "room.warn"));
        Assert.True(access.RoleAllows("yonetici", "room.kick"));
        Assert.False(access.RoleAllows("yonetici", "room.ban"));
        Assert.False(access.RoleAllows("yonetici", "room.announce"));
        Assert.True(access.SetFeature("yonetici", "room.ban", true));
        foreach (string f in new[] { "room.warn", "room.kick", "room.ban", "room.announce" })
        {
            Assert.False(access.SetFeature("oyuncu", f, true));
            Assert.True(access.RoleAllows("admin", f));
        }
        var written = new AccessService(Catalog, new MemoryStore { Data = new AccessData("r", new[] { new StoredUser("k", "n", "oyuncu") },
            new[] { new StoredGrant("oyuncu", "room.ban", true) }) }, () => "x");
        Assert.False(written.Allows("k", "room.ban"));
        Assert.DoesNotContain("room.ban", written.FeaturesOf("oyuncu"));
    }
}
