using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class DepositRuleTests
{
    [Theory]
    [InlineData(false, false, true)]   // own game
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]     // guest at a host with the mod
    [InlineData(true, false, false)]   // guest at a host without it: that host's rules
    public void Lifted_only_in_your_own_game_or_at_a_modded_host(bool guest, bool joined, bool lifted) =>
        Assert.Equal(lifted, DepositRule.Lifted(guest, joined));

    [Theory]
    [InlineData(20f)] [InlineData(5_000f)] [InlineData(250_000_000f)] [InlineData(1_000_000_000f)]
    public void The_games_sums_never_hold_back_any_cash_it_can_hold(float cash)
    {
        const float limit = 10_000f;
        Assert.Equal(cash, MathF.Min(cash, limit - DepositRule.LiftedTotal));   // "all" and the chosen amount
        Assert.True(limit >= cash + DepositRule.LiftedTotal);                   // the fixed buttons
        Assert.True(DepositRule.LiftedTotal < limit);                           // the Deposit button
    }
}
