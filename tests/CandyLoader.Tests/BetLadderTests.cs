using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class BetLadderTests
{
    [Fact] public void Builds_1_2_5_series_between_limits() =>
        Assert.Equal(new[] { 10, 20, 50, 100, 200, 500, 1000, 2000, 5000 }, BetLadder.Build(10, 5000));
    [Fact] public void Keeps_uneven_limits() =>
        Assert.Equal(new[] { 3, 5, 10, 20, 50, 75 }, BetLadder.Build(3, 75));
    [Fact] public void Equal_limits_give_one_entry() => Assert.Equal(new[] { 250 }, BetLadder.Build(250, 250));
    [Fact] public void Widest_range_stays_within_max_steps()
    {
        var list = BetLadder.Build(1, 1_000_000);
        Assert.Equal(1, list[0]); Assert.Equal(1_000_000, list[^1]);
        Assert.True(list.Length <= BetLadder.MaxSteps);
    }
    [Theory]
    [InlineData(0, 100)] [InlineData(-5, 100)] [InlineData(100, 50)] [InlineData(1, 1_000_001)]
    public void Rejects_invalid_limits(int lo, int hi)
    {
        Assert.NotNull(BetLadder.Validate(lo, hi));
        Assert.Throws<ArgumentException>(() => BetLadder.Build(lo, hi));
    }
    [Theory]
    [InlineData("", "100")] [InlineData("abc", "100")] [InlineData("10", "1e3")] [InlineData("10", " ")]
    public void TryParse_rejects_non_numbers(string lo, string hi)
    {
        Assert.False(BetLadder.TryParse(lo, hi, out _, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
    [Fact] public void TryParse_accepts_trimmed_numbers_and_validates()
    {
        Assert.True(BetLadder.TryParse(" 10 ", "5000", out var lo, out var hi, out var error));
        Assert.Equal((10, 5000, (string?)null), (lo, hi, error));
        Assert.False(BetLadder.TryParse("500", "10", out _, out _, out _));
    }
    [Theory]
    [InlineData(150, 3)] [InlineData(149, 3)] [InlineData(1, 0)] [InlineData(999_999, 8)] [InlineData(35, 1)]
    public void NearestIndex_picks_closest_lower_on_tie(int amount, int expected) =>
        Assert.Equal(expected, BetLadder.NearestIndex(new[] { 10, 20, 50, 100, 200, 500, 1000, 2000, 5000 }, amount));
    [Theory]
    [InlineData(10, 1, 20)] [InlineData(20, 1, 50)] [InlineData(50, 1, 100)] [InlineData(10, -1, 5)]
    [InlineData(3, 1, 5)] [InlineData(3, -1, 2)] [InlineData(75, 1, 100)] [InlineData(75, -1, 50)]
    [InlineData(1, -1, 1)] [InlineData(1_000_000, 1, 1_000_000)] [InlineData(500_000, 1, 1_000_000)]
    [InlineData(0, 1, 1)] [InlineData(2_000_000, -1, 1_000_000)]
    public void Step_moves_to_next_1_2_5_value_within_limits(int current, int direction, int expected) =>
        Assert.Equal(expected, BetLadder.Step(current, direction));

    [Theory]
    [InlineData(1_000_000, 1, 2_000_000)] [InlineData(50_000_000, 1, 100_000_000)]
    [InlineData(100_000_000, 1, 100_000_000)] [InlineData(100_000_000, -1, 50_000_000)]
    public void Plinko_steps_go_on_to_its_own_ceiling(int current, int direction, int expected) =>
        Assert.Equal(expected, BetLadder.Step(current, direction, PlinkoNet.MaxRound));

    [Fact] public void Slots_keep_their_ceiling_and_text()
    {
        Assert.Equal("En yüksek bahis en çok 1.000.000 olabilir.", BetLadder.Validate(1, 1_000_001));
        Assert.Null(BetLadder.Validate(1, 100_000_000, PlinkoNet.MaxRound));
    }

    [Theory]
    [InlineData(1_000_000, "The maximum stake is 1,000,000.")] [InlineData(100_000_000, "The maximum stake is 100,000,000.")]
    public void Every_ceiling_text_has_its_english(int most, string english) =>
        Assert.Equal(english, PlinkoEnglish.Message(BetLadder.Validate(1, most + 1, most)!));
}
