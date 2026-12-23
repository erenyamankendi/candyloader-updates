using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class PlinkoBatchTests
{
    private const string Center = "LRLRLRLRLRLR";
    private const string Edge = "LLLLLLLLLLLL";
    private static readonly Guid Id = Guid.NewGuid();

    private static ActionSpec Handler(Func<int,int> next, Func<double>? now = null) =>
        PlinkoNet.Spec(next, now ?? (() => 0)).Actions.Single();

    private static ActionOutcome Fire(ActionSpec handler, int bet, int count, PlinkoNet.Limits? limits = null)
    {
        var state = new WorldState();
        if (limits != null) state.Set(PlinkoNet.Key, PlinkoNet.EncodeLimits(limits));
        return handler.Handle(new ActionContext("player", TestAccess.Player, PlinkoNet.EncodeDrop(bet, Id, count), state));
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(5)] [InlineData(10)]
    public void Each_ball_has_its_own_twelve_draws_and_one_immutable_result(int count)
    {
        Assert.Equal(new[] {1,2,3,5,10}, PlinkoNet.Counts);
        Assert.False(PlinkoNet.Counts is int[]);
        var paths = Enumerable.Range(0, count).Select(i => new string('R',i)+new string('L',12-i)).ToArray();
        var bits = string.Concat(paths);
        int calls = 0;
        var outcome = Fire(Handler(bound => { Assert.Equal(2,bound); return bits[calls++] == 'R' ? 1 : 0; }), 10, count);
        Assert.Null(outcome.Error);
        Assert.Empty(outcome.Broadcast);
        Assert.Empty(outcome.StateChanges);
        Assert.Equal(12 * count, calls);
        var evt = Assert.Single(outcome.ToSender);
        Assert.True(PlinkoNet.TryDecodeResult(evt.Data, out var result));
        var expected = PlinkoNet.Result.FromPaths(10, Id, paths);
        Array.Fill(paths, "bad");
        Assert.Equal(expected, result);
        Assert.Equal(10 * count, result!.TotalBet);
        Assert.Equal(Enumerable.Range(0,count).Sum(i=>PlinkoNet.Win(10,i)), result.TotalWin);
        for (int i=0;i<count;++i)
        {
            Assert.Equal(i, result.SlotAt(i));
            Assert.Equal(bits.Substring(i*12,12), result.PathAt(i));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => result.SlotAt(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.PathAt(count));
        var data = PlinkoNet.EncodeDrop(10, Id, count);
        Assert.True(PlinkoNet.TryDecodeDrop(data,out int stake,out Guid id,out int n));
        Assert.Equal(count,n);
        Assert.Equal(10,stake);
        Assert.Equal(Id,id);
        Assert.Equal(count == 1,PlinkoNet.TryDecodeDrop(data,out _,out _));
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(4)] [InlineData(6)] [InlineData(7)] [InlineData(8)]
    [InlineData(9)] [InlineData(11)] [InlineData(int.MaxValue)] [InlineData(int.MinValue)]
    public void Unsupported_count_is_rejected_before_randomness_or_waiting(int count)
    {
        var outcome = Fire(Handler(_ => throw new InvalidOperationException()), 20, count);
        Assert.Equal(PlinkoNet.InvalidBet, outcome.Error);
        Assert.Empty(outcome.ToSender);
        Assert.False(new PlinkoRound().TryStart(20, 0, count));
    }

    [Theory]
    [InlineData(9,10)] [InlineData(101,10)] [InlineData(201,5)] [InlineData(334,3)]
    [InlineData(int.MaxValue,10)] [InlineData(int.MinValue,10)]
    public void Limits_check_minimum_per_marble_and_maximum_per_batch_without_overflow(int bet,int count)
    {
        var outcome = Fire(Handler(_ => throw new InvalidOperationException()),bet,count);
        Assert.Equal(PlinkoNet.OutOfLimits(PlinkoNet.DefaultLimits,count),outcome.Error);
        Assert.Empty(outcome.ToSender);
    }

    [Fact]
    public void Maximum_legal_aggregate_is_bounded_and_rounding_is_per_ball()
    {
        var huge = Fire(Handler(_=>0),10000000,10,new PlinkoNet.Limits(1,PlinkoNet.MaxRound));
        Assert.True(PlinkoNet.TryDecodeResult(Assert.Single(huge.ToSender).Data,out var result));
        Assert.Equal(100000000,result!.TotalBet);
        Assert.Equal(2000000000,result.TotalWin);
        var tiny = PlinkoNet.Result.FromPaths(1,Id,Center,Center,Center);
        Assert.Equal(0,tiny.TotalWin);
        Assert.False(new PlinkoRound().TryStart(10000001,0,10));
        Assert.Throws<ArgumentException>(()=>PlinkoNet.Result.FromPaths(int.MaxValue,Id,Edge,Edge));
    }

    [Fact]
    public void A_batch_consumes_one_cooldown_only_after_all_paths_are_ready()
    {
        int calls = 0;
        double clock = 12;
        var drop = Handler(_=>++calls==120 ? throw new InvalidOperationException() : 1, ()=>clock);
        Assert.Throws<InvalidOperationException>(()=>Fire(drop,100,10));
        Assert.Null(Fire(drop,100,10).Error);
        clock += 2.49;
        Assert.Equal(PlinkoNet.TooSoon,Fire(drop,100,1).Error);
        Assert.Equal(240,calls);
        clock = 14.5;
        Assert.Null(Fire(drop,10,3).Error);
        Assert.Equal(276,calls);
    }

    [Fact]
    public void Malformed_secondary_ball_or_count_rejects_the_whole_group()
    {
        var text = PlinkoNet.EncodeResult(PlinkoNet.Result.FromPaths(10, Id, Edge,Center));
        const string valid = "{\"path\":\"LRLRLRLRLRLR\",\"slot\":6,\"win\":5}";
        Assert.Contains(valid,text);
        foreach (string bad in new[]{
            text.Replace("\"count\":2", "\"count\":1"),text.Replace("\"count\":2","\"count\":3"),
            text.Replace("\"count\":2,",""),text.Replace(Center,"X"),text.Replace("\"slot\":6","\"slot\":5"),
            text.Replace("\"win\":5","\"win\":6"),text.Replace(valid,"null"),text.Replace(valid,"{}"),
            text.Replace("\"bet\":10","\"bet\":2147483647"),text.Replace(valid,valid+","+valid),
            "{\"roundId\":\""+Id+"\",\"bet\":10,\"path\":\""+Edge+"\",\"slot\":0,\"win\":200}"
        })
        {
            Assert.NotEqual(text,bad);
            Assert.False(PlinkoNet.TryDecodeResult(bad,out var result));
            Assert.Null(result);
        }
        Assert.False(PlinkoNet.TryDecodeDrop("{\"roundId\":\""+Id+"\",\"bet\":10}",out _,out _,out _));
    }

    [Fact]
    public void Full_stake_is_required_before_posting_even_if_the_first_ball_wins()
    {
        var batch = new PlinkoRound();
        Assert.True(batch.TryStart(100,0,5));
        var result = PlinkoNet.Result.FromPaths(100,batch.RoundId,Edge,Center,Center,Center,Center);
        Assert.Equal(PlinkoRound.Settlement.InsufficientFunds,
            batch.Settle(result, 1, 499, _ => throw new InvalidOperationException()));
        Assert.False(batch.TryLand(5,true,out _));
        Assert.Equal(PlinkoRound.Settlement.Ignored,
            batch.Settle(result, 2, 500, _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void Count_mismatch_timeout_and_duplicate_must_never_post_a_partial_net()
    {
        var batch = new PlinkoRound();
        var ledger = new List<int>();
        bool Post(int delta) { ledger.Add(delta); return true; }
        Assert.True(batch.TryStart(100,0,3));
        var stale = PlinkoNet.Result.FromPaths(100,batch.RoundId,Edge,Center,Center);
        Assert.Equal(PlinkoRound.Settlement.Ignored,batch.Settle(stale,8,300,Post));
        Assert.True(batch.Cancel());
        Assert.True(batch.TryStart(100,9,3));
        var result = PlinkoNet.Result.FromPaths(100,batch.RoundId,Center,Center,Center);
        foreach (var wrong in new[]{ stale, PlinkoNet.Result.FromPaths(100,batch.RoundId,Edge,Center),
                     PlinkoNet.Result.FromPaths(100,batch.RoundId,Center),result with {Win=1999} })
            Assert.Equal(PlinkoRound.Settlement.Ignored,batch.Settle(wrong,9.1,300,Post));
        Assert.Empty(ledger);
        Assert.Equal(PlinkoRound.Settlement.Applied,batch.Settle(result,9.2,300,Post));
        Assert.True(batch.TryLand(9.3,true,out int win));
        Assert.Equal(150,win);
        Assert.Equal(PlinkoRound.Settlement.Ignored,batch.Settle(result,9.4,300,Post));
        Assert.False(batch.TryLand(20,true,out _));
        Assert.Equal(-150,Assert.Single(ledger));
    }

    [Theory]
    [InlineData(1,3.0)] [InlineData(2,3.18)] [InlineData(3,3.36)] [InlineData(5,3.72)] [InlineData(10,4.62)]
    public void Balls_overlap_and_input_stays_locked_until_last_landing(int count,double duration)
    {
        var batch = new PlinkoRound();
        Assert.True(batch.TryStart(10,0,count));
        var result = PlinkoNet.Result.FromPaths(10,batch.RoundId,Enumerable.Repeat(Center,count).ToArray());
        Assert.True(batch.Accept(result,1));
        Assert.Equal(duration,PlinkoRound.Duration(count),10);
        for (int i=0;i<count;i++)
        {
            double release = i*.18;
            double At(double time) => PlinkoRound.BallProgress(batch.Progress(1+time),i,count);
            if (i>0) Assert.True(At(release-.001)<0);
            Assert.Equal(0,At(release));
            Assert.Equal(.5,At(release+1.5),10);
            Assert.Equal(1,At(release+3));
            Assert.InRange(At(1.9),.001,.999);
        }
        Assert.False(batch.TryStart(10,2,1));
        Assert.False(batch.TryLand(1+duration-.001,false,out _));
        Assert.True(batch.TryLand(1+duration,false,out int win));
        Assert.Equal(5*count, win);
    }
}
