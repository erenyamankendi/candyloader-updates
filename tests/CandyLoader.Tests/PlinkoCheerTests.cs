using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class PlinkoCheerTests
{
    private double _now;
    private const int Draw = 0; // the lowest draw always ends in the first 20× slot

    private ActionSpec Table(bool names = true) =>
        PlinkoNet.Spec(_ => Draw, () => _now, names ? key => key.Length == 0 ? "Sahip" : "Konuk" : null).Actions.Single();

    private static ActionOutcome Play(ActionSpec table, string member = "gizli-anahtar", int bet = 100, int count = 1)
    {
        var o = table.Handle(new ActionContext(member, TestAccess.Player, PlinkoNet.EncodeDrop(bet, Guid.NewGuid(), count), new WorldState()));
        Assert.Null(o.Error);
        return o;
    }

    [Fact]
    public void A_top_slot_is_told_to_everybody_with_the_name_and_never_the_key()
    {
        var o = Play(Table());
        Assert.True(PlinkoNet.TryDecodeResult(o.ToSender.Single().Data, out var result));
        Assert.Equal(20 * 100, result!.TotalWin); // the draw really ended in a 20× slot
        var e = Assert.Single(o.Broadcast);
        Assert.Equal((PlinkoNet.ModuleId, PlinkoCheer.Event), (e.Module, e.Name));
        Assert.DoesNotContain("gizli-anahtar", e.Data);
        var cheer = PlinkoCheer.Decode(e.Data)!;
        Assert.Equal((result.RoundId, "Konuk", 2000, 1), (cheer.RoundId, cheer.Name, cheer.Win, cheer.Count));
        Assert.Equal("Konuk 2.000 $ kazandı!", cheer.Text);
        Assert.True(cheer.Delay > PlinkoRound.Duration(1)); // after the ball, not before it
    }

    [Fact]
    public void Only_a_top_slot_counts_and_one_ball_of_ten_is_enough()
    {
        var id = Guid.NewGuid();
        Assert.False(PlinkoCheer.Deserves(PlinkoNet.Result.FromPaths(100, id, "RRRRRRRRRRRL")));
        Assert.True(PlinkoCheer.Deserves(PlinkoNet.Result.FromPaths(100, id, "LLLLLLLLLLLL")));
        Assert.True(PlinkoCheer.Deserves(PlinkoNet.Result.FromPaths(100, id, "RLRLRLRLRLRL", "RRRRRRRRRRRR")));
    }

    [Fact]
    public void The_room_hears_at_most_one_in_the_pause_but_every_round_still_pays()
    {
        var table = Table();
        Assert.Single(Play(table, "a").Broadcast);
        _now = PlinkoCheer.PauseSeconds - .1;
        var second = Play(table, "b");
        Assert.Empty(second.Broadcast);
        Assert.Single(second.ToSender);
        _now = PlinkoCheer.PauseSeconds + 5;
        Assert.Single(Play(table, "a").Broadcast);
        Assert.Empty(Play(Table(names: false)).Broadcast);
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("çöp")] [InlineData("{}")]
    [InlineData("{\"roundId\":\"00000000-0000-0000-0000-000000000001\",\"name\":\"A\",\"win\":0,\"count\":1}")]
    [InlineData("{\"roundId\":\"00000000-0000-0000-0000-000000000001\",\"name\":\"A\",\"win\":5,\"count\":4}")]
    [InlineData("{\"roundId\":\"00000000-0000-0000-0000-000000000001\",\"name\":\"  \",\"win\":5,\"count\":1}")]
    public void A_bad_message_is_ignored(string? data) => Assert.Null(PlinkoCheer.Decode(data));

    [Fact]
    public void A_long_name_is_cut()
    {
        string text = PlinkoCheer.Decode(new PlinkoCheer(Guid.NewGuid(), new string('x', 200), 2_000_000_000, 10).Encode())!.Text;
        Assert.True(text.Length <= 80);
        Assert.EndsWith("2.000.000.000 $ kazandı!", text);
    }
}
