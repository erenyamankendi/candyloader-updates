using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class WithdrawRuleTests
{
    [Fact]
    public void As_many_amounts_as_the_screen_has_buttons_and_the_last_holds_nothing_back()
    {
        Assert.Equal(6, WithdrawRule.Amounts.Count);
        for (int i = 1; i < 6; i++) Assert.True(WithdrawRule.Amounts[i] > WithdrawRule.Amounts[i - 1]);
        Assert.Equal(120_000_000f, MathF.Min(120_000_000f, WithdrawRule.Amounts[5])); // "Max" with 120 million in the bank
    }

    [Theory]
    [InlineData(120_000_000f, 0f, 120_000_000f)]
    [InlineData(5_000_000f, 999_000_000f, 1_000_000f)]     // more would be lost: the game holds 1 billion in cash
    [InlineData(100f, 1_000_000_000f, 0f)]
    [InlineData(100f, 2_000_000_000f, 0f)]
    [InlineData(0f, 50f, 0f)]
    public void Never_more_than_the_pocket_can_hold(float asked, float cash, float given) =>
        Assert.Equal(given, WithdrawRule.Allowed(asked, cash));
}
