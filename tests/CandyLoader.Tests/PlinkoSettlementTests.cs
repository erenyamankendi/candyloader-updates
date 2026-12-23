using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class PlinkoSettlementTests
{
    private static PlinkoNet.Result Start(PlinkoRound round, int stake, int slot)
    {
        Assert.True(round.TryStart(stake, 0));
        string path = new string('R', slot) + new string('L', PlinkoNet.Rows - slot);
        return new PlinkoNet.Result(stake, path, slot, PlinkoNet.Win(stake, slot), round.RoundId);
    }

    [Theory]
    [InlineData(100, 0, 1900)]
    [InlineData(100, 6, -50)]
    [InlineData(1, 6, -1)]
    [InlineData(1, 4, 0)]
    public void Net_change_is_final_before_the_animation_and_never_repeated(int stake, int slot, int net)
    {
        var ball = new PlinkoRound();
        var result = Start(ball, stake, slot);
        var ledger = new List<int>();
        bool Post(int delta) { ledger.Add(delta); return true; }
        Assert.Equal(PlinkoRound.Settlement.Applied, ball.Settle(result, 1, stake, Post));
        Assert.Equal(net, ledger.Sum());
        Assert.Equal(PlinkoRound.Settlement.Ignored, ball.Settle(result, 1.1, stake, Post));
        Assert.True(ball.TryLand(1.2, true, out int gross));
        Assert.Equal(net + stake, gross);
        Assert.False(ball.TryLand(5, true, out _));
        Assert.Equal(PlinkoRound.Settlement.Ignored, ball.Settle(result, 6, stake, Post));
        Assert.Equal(net == 0 ? 0 : 1, ledger.Count);
    }

    [Theory]
    [InlineData(null, PlinkoRound.Settlement.Unavailable)]
    [InlineData(float.NaN, PlinkoRound.Settlement.Unavailable)]
    [InlineData(99f, PlinkoRound.Settlement.InsufficientFunds)]
    public void A_winning_ball_still_requires_the_full_stake(float? balance, PlinkoRound.Settlement expected)
    {
        var ball = new PlinkoRound();
        var result = Start(ball, 100, 0);
        Assert.Equal(expected, ball.Settle(result, 1, balance, _ => throw new Exception("must not run")));
        Assert.Equal(PlinkoRound.Phase.Idle, ball.State);
        Assert.False(ball.TryLand(4, true, out _));
    }

    [Fact]
    public void Failed_transaction_and_stale_reply_cannot_charge_a_new_round()
    {
        var ball = new PlinkoRound();
        var first = Start(ball, 100, 0);
        Assert.Equal(PlinkoRound.Settlement.Unavailable, ball.Settle(first, 1, 100, _ => false));
        var second = Start(ball, 100, 6);
        var ledger = new List<int>();
        bool Post(int delta) { ledger.Add(delta); return true; }
        Assert.Equal(PlinkoRound.Settlement.Ignored, ball.Settle(first, 2, 100, Post));
        Assert.Equal(PlinkoRound.Settlement.Applied, ball.Settle(second, 3, 100, Post));
        Assert.Equal(-50, Assert.Single(ledger));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(100)]
    [InlineData(1000000)]
    public void Displayed_return_matches_every_path_including_rounding(int bet)
    {
        long total = 0;
        int paths = 1 << PlinkoNet.Rows;
        for (uint bits = 0; bits < paths; bits++)
            total += PlinkoNet.Win(bet, System.Numerics.BitOperations.PopCount(bits));
        Assert.Equal(total * 100.0 / (paths * (double)bet), PlinkoNet.ReturnPercent(bet), 8);
    }
}
