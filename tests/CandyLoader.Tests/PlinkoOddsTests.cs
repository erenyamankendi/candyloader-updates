using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public sealed class PlinkoOddsTests
{
    private static PlinkoOdds Create(int[] values)
    {
        Assert.True(PlinkoOdds.TryCreate(values, out var profile));
        return Assert.IsType<PlinkoOdds>(profile);
    }

    [Fact]
    public void Default_repeats_every_original_path_and_exact_rounded_return()
    {
        var profile = PlinkoOdds.Default;
        var slots = new int[13];
        int gross = 0;
        for (int mask = 0; mask < 4096; mask++)
        {
            int n = 0;
            var path = profile.Draw(bound => { Assert.Equal(2, bound); return (mask >> n++) & 1; });
            Assert.Equal(12, n);
            for (int i = 0; i < 12; ++i) Assert.Equal((mask & (1 << i)) == 0 ? 'L' : 'R', path[i]);
            int slot = path.Count(c => c == 'R');
            slots[slot]++;
            gross += PlinkoNet.Win(11, slot);
        }
        Assert.Equal(4096, profile.Total);
        Assert.Equal(slots, Enumerable.Range(0, 13).Select(i => profile[i]));
        Assert.Equal(100.0 * gross / (4096 * 11), profile.ReturnPercent(11));
        Assert.Same(profile, Create(slots));
        Assert.True(Create(slots.Select(i => i * 2).ToArray()).IsDefault);
    }

    [Fact]
    public void Every_path_is_reachable_for_its_custom_destination_only()
    {
        var oneHot = Enumerable.Range(0, 13).Select(i => { var w = new int[13]; w[i] = 1; return Create(w); }).ToArray();
        for (int mask = 0; mask < 4096; mask++)
        {
            string expected = new(Enumerable.Range(0,12).Select(i => (mask & (1 << i)) == 0 ? 'L' : 'R').ToArray());
            int rights = expected.Count(c => c == 'R');
            var profile = oneHot[rights];
            bool ticket = true;
            var path = profile.Draw(bound => {
                if (ticket) { ticket = false; Assert.Equal(1, bound); return 0; }
                // Probe the exact split at every non-forced prefix: right tickets [0, rights).
                Assert.InRange(rights, 1, bound - 1);
                return expected[12 - bound] == 'R' ? --rights : rights;
            });
            Assert.False(ticket);
            Assert.Equal(expected, path);
        }
    }

    [Fact]
    public void Full_integer_ranges_include_each_ticket_once_and_skip_zero_slots()
    {
        foreach (var weights in new[] { Enumerable.Repeat(10000,13).ToArray(), new[]{0,1,0,0,9999,0,0,2,0,1,0,0,0} })
        {
            var profile = Create(weights);
            int start = 0;
            for (int i = 0; i < weights.Length; i++)
                for (int n = 0; n < weights[i]; n++) Assert.Equal(i, profile.SlotForTicket(start++));
            Assert.Equal(start, profile.Total);
            Assert.Throws<ArgumentOutOfRangeException>(() => profile.SlotForTicket(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => profile.SlotForTicket(start));
            Assert.True(PlinkoOdds.TryDecode(profile.Encode(), out var copy));
            Assert.Equal(profile, copy);
        }
    }

    [Fact]
    public void Custom_snapshot_is_immutable_and_uses_per_ball_integer_payouts()
    {
        int[] weights = {0,0,0,0,0,1,3,0,0,0,0,0,0};
        var profile = Create(weights);
        weights[5] = 999;
        Assert.Equal(1, profile[5]);
        Assert.Equal(4, profile.Total);
        Assert.False(profile.IsDefault);
        Assert.Equal(100.0 * (9 + 3 * 5) / 44, profile.ReturnPercent(11));
        Assert.Equal(0, profile.ReturnPercent(0));
    }

    [Fact]
    public void Reject_invalid_weights_and_noncanonical_wire_data()
    {
        Assert.False(PlinkoOdds.TryCreate(null, out _));
        foreach (var values in new[] { new int[13], new int[12], new int[14], Enumerable.Repeat(-1,13).ToArray(),
                    Enumerable.Repeat(10001,13).ToArray() })
            Assert.False(PlinkoOdds.TryCreate(values, out _));
        foreach (string? value in new[] { null, "", "0,0,0,0,0,0,0,0,0,0,0,0,0", "01", "0" + PlinkoOdds.Default.Encode(),
                   "+" + PlinkoOdds.Default.Encode(), PlinkoOdds.Default.Encode() + " ", PlinkoOdds.Default.Encode() + ",0" })
            Assert.False(PlinkoOdds.TryDecode(value, out _));
    }

    [Fact]
    public void Host_rejects_stale_quotes_before_rng_or_cooldown_and_commits_the_approved_profile_to_each_ball()
    {
        int next = 0;
        var profile = Create(new[] {1,0,0,0,0,0,0,0,0,0,0,0,1});
        var state = new WorldState();
        state.Set(PlinkoNet.OddsKey, profile.Encode());
        var handler = PlinkoNet.Spec(n => next++ % n, () => 0).Actions.Single();
        ActionOutcome Drop(PlinkoOdds quote) => handler.Handle(new ActionContext("player", TestAccess.Player,
            PlinkoNet.EncodeDrop(10, Guid.NewGuid(), 10, quote), state));
        Assert.Equal(PlinkoNet.OddsChanged, Drop(PlinkoOdds.Default).Error);
        Assert.Equal(0, next);
        var reply = Drop(profile);
        Assert.Null(reply.Error);
        Assert.Equal(10,next);
        Assert.True(PlinkoNet.TryDecodeResult(Assert.Single(reply.ToSender).Data, out var result));
        Assert.Equal(profile, result!.Odds);
        Assert.Equal(10, result.Count);
        for (int i = 0; i < 10; i++) Assert.Equal((i % 2) * 12, result.SlotAt(i));
    }

    [Fact]
    public void Legacy_or_impossible_quotes_are_rejected()
    {
        var profile = Create(new[] {1,0,0,0,0,0,0,0,0,0,0,0,0});
        var id = Guid.NewGuid();
        var drop = PlinkoNet.EncodeDrop(10,id,1,profile);
        var legacy = drop.Replace("\"odds\":\"" + profile.Encode() + "\"", "\"v3\":true");
        Assert.False(PlinkoNet.TryDecodeDrop(legacy,out _,out _,out _));
        var impossible = PlinkoNet.Result.FromPaths(10,id,"RRRRRRRRRRRR") with { Odds = profile };
        Assert.False(PlinkoNet.TryDecodeResult(PlinkoNet.EncodeResult(impossible),out _));
    }
}
