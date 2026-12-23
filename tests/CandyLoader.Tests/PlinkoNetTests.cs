using System;
using System.Collections.Generic;
using System.Linq;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class PlinkoNetTests
{
    // ---- helpers ----

    private const string RoundPrefix = "{\"roundId\":\"00000000-0000-0000-0000-000000000001\",\"count\":1,\"odds\":\"1,12,66,220,495,792,924,792,495,220,66,12,1\",";
    private static readonly Guid ExampleId = new("00000000-0000-0000-0000-000000000001");
    private static string EncodeDrop(int bet) => PlinkoNet.EncodeDrop(bet, Guid.NewGuid());

    /// <summary>A randomness source that replays the given bits (0 = left, 1 = right) and checks the bound.</summary>
    private static Func<int, int> Bits(string path)
    {
        var i = 0;
        return bound =>
        {
            Assert.Equal(2, bound);
            return path[i++ % path.Length] == 'R' ? 1 : 0;
        };
    }

    private sealed class Clock { public double Now; }

    private static ActionSpec Drop(Func<int, int> nextInt, Clock clock)
    {
        var spec = PlinkoNet.Spec(nextInt, () => clock.Now);
        return Assert.Single(spec.Actions);
    }

    private static WorldState State(string? limits = null)
    {
        var s = new WorldState();
        if (limits != null) s.Set(PlinkoNet.Key, limits);
        return s;
    }

    private static ActionOutcome Run(ActionSpec drop, string data, WorldState? state = null, string member = "m1",
        string role = TestAccess.Player) => drop.Handle(new ActionContext(member, role, data, state ?? State()));

    private static PlinkoNet.Result ResultOf(ActionOutcome o)
    {
        Assert.Null(o.Error);
        Assert.Empty(o.Broadcast);
        Assert.Empty(o.StateChanges);
        var e = Assert.Single(o.ToSender);
        Assert.Equal("plinko", e.Module);
        Assert.Equal("result", e.Name);
        Assert.True(PlinkoNet.TryDecodeResult(e.Data, out var r));
        return r!;
    }

    private static void Refused(ActionOutcome o, string error)
    {
        Assert.Equal(error, o.Error);
        Assert.Empty(o.Broadcast);
        Assert.Empty(o.ToSender);
        Assert.Empty(o.StateChanges);
    }

    // ---- exact values ----

    [Fact] public void Constants_are_the_planned_ones()
    {
        Assert.Equal("plinko", PlinkoNet.ModuleId);
        Assert.Equal(4, PlinkoNet.Version);
        Assert.Equal("plinko.limits", PlinkoNet.Key);
        Assert.Equal("drop", PlinkoNet.ActionDrop);
        Assert.Equal("result", PlinkoNet.EventResult);
        Assert.Equal(12, PlinkoNet.Rows);
        Assert.Equal(2.5, PlinkoNet.CooldownSeconds);
        Assert.Equal(new[] { 2000, 500, 200, 140, 110, 90, 50, 90, 110, 140, 200, 500, 2000 }, PlinkoNet.Multipliers);
        Assert.Equal(new PlinkoNet.Limits(10, 1000), PlinkoNet.DefaultLimits);
    }

    [Fact] public void Multipliers_cannot_be_changed_from_outside() =>
        Assert.False(PlinkoNet.Multipliers is int[]);

    // ---- limits codec ----

    [Fact] public void Limits_are_written_in_the_planned_shape()
    {
        Assert.Equal("{\"min\":10,\"max\":1000}", PlinkoNet.EncodeLimits(PlinkoNet.DefaultLimits));
        Assert.Equal("{\"min\":1,\"max\":1000000}", PlinkoNet.EncodeLimits(new PlinkoNet.Limits(1, 1000000)));
    }

    [Theory]
    [InlineData(10, 1000)] [InlineData(1, 1)] [InlineData(1, 1000000)] [InlineData(1000000, 1000000)]
    public void Limits_round_trip(int min, int max)
    {
        Assert.True(PlinkoNet.TryDecodeLimits(PlinkoNet.EncodeLimits(new PlinkoNet.Limits(min, max)), out var l));
        Assert.Equal(new PlinkoNet.Limits(min, max), l);
    }

    [Fact] public void Decode_is_structural_only_so_validate_can_name_the_fault()
    {
        Assert.True(PlinkoNet.TryDecodeLimits("{\"min\":0,\"max\":5}", out var l));
        Assert.Equal(new PlinkoNet.Limits(0, 5), l);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("garbage")]
    [InlineData("{}")]
    [InlineData("{\"min\":10}")]
    [InlineData("{\"max\":10}")]
    [InlineData("{\"min\":null,\"max\":10}")]
    [InlineData("{\"min\":\"10\",\"max\":1000}")]
    [InlineData("{\"min\":10.5,\"max\":1000}")]
    [InlineData("{\"min\":10,\"max\":99999999999}")]
    [InlineData("{\"Min\":10,\"Max\":1000}")]
    [InlineData("{\"min\":10,\"max\":1000} x")]
    public void Malformed_limits_fail_decode(string text)
    {
        Assert.False(PlinkoNet.TryDecodeLimits(text, out var l));
        Assert.Null(l);
        Assert.Equal("Geçersiz bahis sınırı.", PlinkoNet.ValidateLimits(text));
    }

    [Fact] public void Null_limits_text_is_refused_without_throwing()
    {
        Assert.False(PlinkoNet.TryDecodeLimits(null!, out var l));
        Assert.Null(l);
        Assert.Equal("Geçersiz bahis sınırı.", PlinkoNet.ValidateLimits(null!));
    }

    [Theory]
    [InlineData(10, 1000)] [InlineData(1, 1)] [InlineData(1, 1000000)] [InlineData(500, 500)]
    [InlineData(10, 100000000)] [InlineData(100000000, 100000000)]
    public void Valid_limits_pass(int min, int max) =>
        Assert.Null(PlinkoNet.ValidateLimits(PlinkoNet.EncodeLimits(new PlinkoNet.Limits(min, max))));

    [Theory]
    [InlineData(0, 10, "En düşük bahis en az 1 olmalı.")]
    [InlineData(-5, 10, "En düşük bahis en az 1 olmalı.")]
    [InlineData(1, 100000001, "En yüksek bahis en çok 100.000.000 olabilir.")]
    [InlineData(20, 10, "En düşük bahis en yüksek bahisten büyük olamaz.")]
    public void Limit_edges_are_refused_with_a_turkish_reason(int min, int max, string error) =>
        Assert.Equal(error, PlinkoNet.ValidateLimits(PlinkoNet.EncodeLimits(new PlinkoNet.Limits(min, max))));

    // ---- slot and win ----

    [Theory]
    [InlineData("LLLLLLLLLLLL", 0)]
    [InlineData("RRRRRRRRRRRR", 12)]
    [InlineData("LRLRLRLRLRLR", 6)]
    [InlineData("RLLLLLLLLLLL", 1)]
    [InlineData("LLLLLLLLLLLR", 1)]
    [InlineData("RRRRRRRRRRRL", 11)]
    public void Slot_is_the_number_of_right_steps(string path, int slot) => Assert.Equal(slot, PlinkoNet.SlotOf(path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("LRLRLRLRLRL")]      // 11
    [InlineData("LRLRLRLRLRLRL")]    // 13
    [InlineData("LRLRLRLRLRLX")]
    [InlineData("lrlrlrlrlrlr")]
    [InlineData("LRLRLR LRLRL")]
    public void Slot_of_a_bad_path_is_minus_one(string? path) => Assert.Equal(-1, PlinkoNet.SlotOf(path!));

    [Theory]
    [InlineData(10, 0, 200)]
    [InlineData(10, 12, 200)]
    [InlineData(10, 6, 5)]
    [InlineData(1, 6, 0)]        // 0.5 floors to 0
    [InlineData(1, 5, 0)]        // 0.9 floors to 0
    [InlineData(1, 4, 1)]        // 1.1 floors to 1
    [InlineData(3, 3, 4)]        // 4.2
    [InlineData(7, 5, 6)]        // 6.3
    [InlineData(15, 6, 7)]       // 7.5
    [InlineData(1000000, 0, 20000000)]
    [InlineData(1000000, 6, 500000)]
    [InlineData(100000000, 12, 2000000000)]
    public void Win_is_floored(int bet, int slot, int win) => Assert.Equal(win, PlinkoNet.Win(bet, slot));

    [Theory]
    [InlineData(10, -1)] [InlineData(10, 13)] [InlineData(0, 0)] [InlineData(-10, 0)]
    public void Win_of_a_bad_bet_or_slot_is_zero(int bet, int slot) => Assert.Equal(0, PlinkoNet.Win(bet, slot));

    [Fact] public void Win_never_overflows()
    {
        Assert.Equal(int.MaxValue, PlinkoNet.Win(int.MaxValue, 0));
        Assert.Equal(int.MaxValue / 2, PlinkoNet.Win(int.MaxValue, 6));
    }

    [Fact] public void Table_pays_back_about_98_percent_over_all_paths()
    {
        long total = 0;
        var perSlot = new int[13];
        for (var bits = 0; bits < 4096; bits++)
        {
            var path = new string(Enumerable.Range(0, 12).Select(i => (bits >> i & 1) == 1 ? 'R' : 'L').ToArray());
            var slot = PlinkoNet.SlotOf(path);
            perSlot[slot]++;
            total += PlinkoNet.Win(100, slot);
        }
        Assert.Equal(new[] { 1, 12, 66, 220, 495, 792, 924, 792, 495, 220, 66, 12, 1 }, perSlot);
        var rtp = total / (4096.0 * 100);
        Assert.InRange(rtp, 0.975, 0.985);
    }

    // ---- drop / result codec ----

    [Fact] public void Drop_is_written_in_the_planned_shape()
    {
        var text = PlinkoNet.EncodeDrop(25, ExampleId);
        Assert.Equal(RoundPrefix + "\"bet\":25}", text);
        Assert.True(PlinkoNet.TryDecodeDrop(text, out var bet, out var id));
        Assert.Equal(25, bet);
        Assert.Equal(ExampleId, id);
    }

    [Fact] public void Result_round_trips_in_the_planned_shape()
    {
        var r = new PlinkoNet.Result(10, "RRRRRRRRRRRR", 12, 200, ExampleId);
        var text = PlinkoNet.EncodeResult(r);
        Assert.Equal(RoundPrefix + "\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":200}]}", text);
        Assert.True(PlinkoNet.TryDecodeResult(text, out var back));
        Assert.Equal(r, back);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("garbage")]
    [InlineData("{\"count\":1,\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":200}]}")] // missing ID
    [InlineData("{\"roundId\":\"00000000-0000-0000-0000-000000000000\",\"count\":1,\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":200}]}")]
    [InlineData("{\"roundId\":\"bad\",\"count\":1,\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":200}]}")]
    [InlineData(RoundPrefix + "\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12}]}")]                       // no win
    [InlineData(RoundPrefix + "\"bet\":10,\"balls\":[{\"path\":null,\"slot\":12,\"win\":200}]}")]
    [InlineData(RoundPrefix + "\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRR\",\"slot\":11,\"win\":50}]}")]             // 11 steps
    [InlineData(RoundPrefix + "\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRRX\",\"slot\":11,\"win\":50}]}")]
    [InlineData(RoundPrefix + "\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":0,\"win\":200}]}")]            // slot does not fit the path
    [InlineData(RoundPrefix + "\"bet\":10,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":999999}]}")]        // win does not fit the table
    [InlineData(RoundPrefix + "\"bet\":0,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":0}]}")]
    [InlineData(RoundPrefix + "\"bet\":-10,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":-200}]}")]
    [InlineData(RoundPrefix + "\"bet\":100000001,\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":2000000020}]}")]
    [InlineData(RoundPrefix + "\"bet\":\"10\",\"balls\":[{\"path\":\"RRRRRRRRRRRR\",\"slot\":12,\"win\":200}]}")]
    public void Malformed_or_inconsistent_results_fail_decode(string text)
    {
        Assert.False(PlinkoNet.TryDecodeResult(text, out var r));
        Assert.Null(r);
    }

    [Fact] public void Null_result_text_is_refused_without_throwing() =>
        Assert.False(PlinkoNet.TryDecodeResult(null!, out _));

    // ---- module ----

    [Fact] public void Spec_describes_the_module()
    {
        var spec = PlinkoNet.Spec(_ => 0, () => 0);
        Assert.Equal("plinko", spec.Id);
        Assert.Equal("Plinko", spec.DisplayName);
        Assert.Equal(4, spec.Version);
        var odds = Assert.Single(spec.Keys, k => k.Key == PlinkoNet.OddsKey);
        Assert.Equal(PlinkoOdds.Default.Encode(), odds.DefaultValue);
        Assert.Equal(PlinkoNet.FeatureEditOdds, odds.EditFeature);
        Assert.Null(odds.Validate(odds.DefaultValue));
        Assert.NotNull(odds.Validate("garbage"));
        var key = Assert.Single(spec.Keys, k => k.Key == PlinkoNet.Key);
        Assert.Equal("plinko.limits", key.Key);
        Assert.Equal("{\"min\":10,\"max\":1000}", key.DefaultValue);
        Assert.Equal(PlinkoNet.FeatureEditLimits, key.EditFeature);
        Assert.Null(key.Validate("{\"min\":5,\"max\":50}"));
        Assert.Equal("Geçersiz bahis sınırı.", key.Validate("garbage"));
        Assert.Equal("En düşük bahis en az 1 olmalı.", key.Validate("{\"min\":0,\"max\":50}"));
        var drop = Assert.Single(spec.Actions);
        Assert.Equal("drop", drop.Name);
        Assert.Equal(PlinkoNet.FeaturePlay, drop.Feature);
    }

    [Theory]
    [InlineData("LLLLLLLLLLLL", 0, 2000)]
    [InlineData("RRRRRRRRRRRR", 12, 2000)]
    [InlineData("LRLRLRLRLRLR", 6, 50)]
    [InlineData("RRLRLLRLRRRL", 7, 90)]
    public void Valid_drop_follows_the_injected_randomness(string path, int slot, int win)
    {
        var r = ResultOf(Run(Drop(Bits(path), new Clock()), PlinkoNet.EncodeDrop(100, ExampleId)));
        Assert.Equal(new PlinkoNet.Result(100, path, slot, win, ExampleId), r);
    }

    [Fact] public void Valid_drop_asks_for_exactly_twelve_coin_flips()
    {
        var calls = 0;
        ResultOf(Run(Drop(bound => { Assert.Equal(2, bound); calls++; return 1; }, new Clock()), EncodeDrop(10)));
        Assert.Equal(12, calls);
    }

    [Fact] public void Real_randomness_always_gives_a_consistent_result()
    {
        var rng = new Random(12345);
        var clock = new Clock();
        var drop = Drop(rng.Next, clock);
        var seen = new HashSet<int>();
        for (var i = 0; i < 500; i++)
        {
            clock.Now += 3;
            var r = ResultOf(Run(drop, EncodeDrop(40)));
            Assert.Equal(40, r.Bet);
            Assert.Equal(12, r.Path.Length);
            Assert.All(r.Path, c => Assert.True(c == 'L' || c == 'R'));
            Assert.Equal(r.Path.Count(c => c == 'R'), r.Slot);
            Assert.Equal(PlinkoNet.Win(40, r.Slot), r.Win);
            seen.Add(r.Slot);
        }
        Assert.True(seen.Count > 5);
    }

    [Fact] public void A_misbehaving_random_source_still_gives_a_well_formed_path()
    {
        var values = new[] { -7, 5, int.MaxValue, int.MinValue, 2, 3, 0, 1, -1, 100, 101, 8 };
        var i = 0;
        var r = ResultOf(Run(Drop(_ => values[i++], new Clock()), EncodeDrop(10)));
        Assert.Equal(12, r.Path.Length);
        Assert.Equal(PlinkoNet.SlotOf(r.Path), r.Slot);
    }

    [Theory]
    [InlineData(10)] [InlineData(1000)] [InlineData(500)]
    public void Bets_at_and_inside_the_default_limits_are_accepted(int bet) =>
        Assert.Equal(bet, ResultOf(Run(Drop(Bits("L"), new Clock()), EncodeDrop(bet))).Bet);

    [Theory]
    [InlineData(9)] [InlineData(1001)] [InlineData(0)] [InlineData(-10)] [InlineData(int.MaxValue)] [InlineData(int.MinValue)]
    public void Bets_outside_the_default_limits_are_refused(int bet) =>
        Refused(Run(Drop(Bits("L"), new Clock()), EncodeDrop(bet)), "Bahis 10 ile 1000 arasında olmalı.");

    [Fact] public void Limits_come_from_the_state()
    {
        var drop = Drop(Bits("L"), new Clock());
        var state = State("{\"min\":50,\"max\":60}");
        Refused(Run(drop, EncodeDrop(49), state), "Bahis 50 ile 60 arasında olmalı.");
        Refused(Run(drop, EncodeDrop(61), state), "Bahis 50 ile 60 arasında olmalı.");
        Assert.Equal(55, ResultOf(Run(drop, EncodeDrop(55), state)).Bet);
    }

    [Fact] public void Limits_are_read_again_for_every_drop()
    {
        var clock = new Clock();
        var drop = Drop(Bits("L"), clock);
        var state = State("{\"min\":50,\"max\":60}");
        ResultOf(Run(drop, EncodeDrop(55), state));
        state.Set(PlinkoNet.Key, "{\"min\":100,\"max\":200}");
        clock.Now = 10;
        Refused(Run(drop, EncodeDrop(55), state), "Bahis 100 ile 200 arasında olmalı.");
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("{\"min\":0,\"max\":5}")]
    [InlineData("{\"min\":1,\"max\":200000000}")]
    [InlineData("{\"min\":90,\"max\":20}")]
    public void Unusable_limits_in_the_state_fall_back_to_the_default(string stored)
    {
        var drop = Drop(Bits("L"), new Clock());
        Refused(Run(drop, EncodeDrop(5), State(stored)), "Bahis 10 ile 1000 arasında olmalı.");
        Assert.Equal(10, ResultOf(Run(drop, EncodeDrop(10), State(stored))).Bet);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("{}")]
    [InlineData("{\"count\":1,\"bet\":100}")] // missing ID
    [InlineData("{\"roundId\":\"00000000-0000-0000-0000-000000000000\",\"count\":1,\"bet\":100}")]
    [InlineData("{\"roundId\":\"bad\",\"count\":1,\"bet\":100}")]
    [InlineData(RoundPrefix + "\"bet\":null}")]
    [InlineData(RoundPrefix + "\"bet\":\"100\"}")]
    [InlineData(RoundPrefix + "\"bet\":100.5}")]
    [InlineData(RoundPrefix + "\"bet\":1e2}")]
    [InlineData(RoundPrefix + "\"bet\":99999999999999999999}")]
    [InlineData(RoundPrefix + "\"bet\":true}")]
    [InlineData(RoundPrefix + "\"bet\":[100]}")]
    [InlineData(RoundPrefix + "\"Bet\":100}")]
    [InlineData(RoundPrefix + "\"bet\":100} trailing")]
    public void Malformed_drop_data_is_refused(string data)
    {
        var flips = 0;
        var drop = Drop(_ => { flips++; return 0; }, new Clock());
        Refused(Run(drop, data), "Geçersiz bahis.");
        Assert.Equal(0, flips);
    }

    [Fact] public void Null_drop_data_is_refused_without_throwing() =>
        Refused(Run(Drop(Bits("L"), new Clock()), null!), "Geçersiz bahis.");

    [Fact] public void Null_state_uses_the_default_limits()
    {
        var drop = Drop(Bits("L"), new Clock());
        var o = drop.Handle(new ActionContext("m1", TestAccess.Player, EncodeDrop(10), null!));
        Assert.Equal(10, ResultOf(o).Bet);
    }

    // ---- cooldown ----

    [Fact] public void Second_drop_inside_the_cooldown_is_refused()
    {
        var clock = new Clock { Now = 100 };
        var drop = Drop(Bits("LR"), clock);
        ResultOf(Run(drop, EncodeDrop(10)));
        clock.Now = 102.49;
        Refused(Run(drop, EncodeDrop(10)), "Önceki topun inmesini bekle.");
    }

    [Fact] public void Drop_is_allowed_again_exactly_at_the_cooldown()
    {
        var clock = new Clock { Now = 100 };
        var drop = Drop(Bits("LR"), clock);
        ResultOf(Run(drop, EncodeDrop(10)));
        clock.Now = 102.5;
        ResultOf(Run(drop, EncodeDrop(10)));
        clock.Now = 104.9;
        Refused(Run(drop, EncodeDrop(10)), "Önceki topun inmesini bekle.");
        clock.Now = 105;
        ResultOf(Run(drop, EncodeDrop(10)));
    }

    [Fact] public void First_drop_is_allowed_whatever_the_clock_says()
    {
        var drop = Drop(Bits("LR"), new Clock { Now = 0 });
        ResultOf(Run(drop, EncodeDrop(10)));
    }

    [Fact] public void A_refused_drop_does_not_restart_the_cooldown()
    {
        var clock = new Clock { Now = 100 };
        var drop = Drop(Bits("LR"), clock);
        ResultOf(Run(drop, EncodeDrop(10)));
        clock.Now = 102;
        Refused(Run(drop, EncodeDrop(10)), "Önceki topun inmesini bekle.");
        Refused(Run(drop, EncodeDrop(5)), "Bahis 10 ile 1000 arasında olmalı.");
        Refused(Run(drop, "x"), "Geçersiz bahis.");
        clock.Now = 102.5;
        ResultOf(Run(drop, EncodeDrop(10)));
    }

    [Fact] public void A_refused_bet_does_not_start_the_cooldown()
    {
        var clock = new Clock { Now = 100 };
        var drop = Drop(Bits("LR"), clock);
        Refused(Run(drop, EncodeDrop(5)), "Bahis 10 ile 1000 arasında olmalı.");
        Refused(Run(drop, "x"), "Geçersiz bahis.");
        ResultOf(Run(drop, EncodeDrop(10)));
    }

    [Fact] public void Members_have_independent_cooldowns()
    {
        var clock = new Clock { Now = 100 };
        var drop = Drop(Bits("LR"), clock);
        ResultOf(Run(drop, EncodeDrop(10), member: "a"));
        clock.Now = 101;
        ResultOf(Run(drop, EncodeDrop(10), member: "b"));
        Refused(Run(drop, EncodeDrop(10), member: "a"), "Önceki topun inmesini bekle.");
        clock.Now = 102.6;
        ResultOf(Run(drop, EncodeDrop(10), member: "a"));
        Refused(Run(drop, EncodeDrop(10), member: "b"), "Önceki topun inmesini bekle.");
    }

    [Fact] public void Member_keys_are_compared_exactly()
    {
        var clock = new Clock { Now = 100 };
        var drop = Drop(Bits("LR"), clock);
        ResultOf(Run(drop, EncodeDrop(10), member: "abc"));
        ResultOf(Run(drop, EncodeDrop(10), member: "ABC"));
    }

    [Fact] public void The_hosts_own_drop_works_and_has_its_own_cooldown()
    {
        var clock = new Clock { Now = 100 };
        var drop = Drop(Bits("LR"), clock);
        ResultOf(Run(drop, EncodeDrop(10), member: "", role: TestAccess.Admin));
        ResultOf(Run(drop, EncodeDrop(10), member: "guest"));
        Refused(Run(drop, EncodeDrop(10), member: "", role: TestAccess.Admin), "Önceki topun inmesini bekle.");
        clock.Now = 103;
        ResultOf(Run(drop, EncodeDrop(10), member: "", role: TestAccess.Admin));
    }

    [Fact] public void A_null_member_key_is_treated_as_the_host()
    {
        var drop = Drop(Bits("LR"), new Clock { Now = 100 });
        ResultOf(Run(drop, EncodeDrop(10), member: null!));
        Refused(Run(drop, EncodeDrop(10), member: ""), "Önceki topun inmesini bekle.");
    }

    [Fact] public void A_clock_that_went_backwards_does_not_lock_a_member_out()
    {
        var clock = new Clock { Now = 5000 };
        var drop = Drop(Bits("LR"), clock);
        ResultOf(Run(drop, EncodeDrop(10)));
        clock.Now = 3;   // e.g. a new session with a restarted clock
        ResultOf(Run(drop, EncodeDrop(10)));
        clock.Now = 4;
        Refused(Run(drop, EncodeDrop(10)), "Önceki topun inmesini bekle.");
    }

    [Fact] public void Each_spec_has_its_own_cooldown_book()
    {
        var clock = new Clock { Now = 100 };
        ResultOf(Run(Drop(Bits("LR"), clock), EncodeDrop(10)));
        ResultOf(Run(Drop(Bits("LR"), clock), EncodeDrop(10)));
    }

    [Fact] public void A_full_cooldown_book_forgets_only_members_whose_cooldown_is_over()
    {
        var clock = new Clock { Now = 100 };
        var drop = Drop(Bits("LR"), clock);
        for (var i = 0; i < 64; i++) ResultOf(Run(drop, EncodeDrop(10), member: "m" + i));

        clock.Now = 101;   // the book is full: this drop prunes it, and nobody's cooldown is over yet
        ResultOf(Run(drop, EncodeDrop(10), member: "late"));
        Refused(Run(drop, EncodeDrop(10), member: "m0"), "Önceki topun inmesini bekle.");
        Refused(Run(drop, EncodeDrop(10), member: "m63"), "Önceki topun inmesini bekle.");

        clock.Now = 103;   // pruned again: the first 64 are over, "late" (101) is not
        ResultOf(Run(drop, EncodeDrop(10), member: "later"));
        ResultOf(Run(drop, EncodeDrop(10), member: "m0"));
        Refused(Run(drop, EncodeDrop(10), member: "late"), "Önceki topun inmesini bekle.");
        Refused(Run(drop, EncodeDrop(10), member: "later"), "Önceki topun inmesini bekle.");
    }

    [Fact] public void A_throwing_random_source_does_not_start_the_cooldown()
    {
        var broken = true;
        var clock = new Clock { Now = 100 };
        var drop = Drop(_ => broken ? throw new InvalidOperationException("rng") : 1, clock);
        Assert.Throws<InvalidOperationException>(() => Run(drop, EncodeDrop(10)));
        broken = false;
        ResultOf(Run(drop, EncodeDrop(10)));
    }

    [Fact]
    public void Late_and_duplicate_results_dont_replace_a_second_drop_at_the_same_stake()
    {
        var round = new PlinkoRound();
        var clock = new Clock();
        var drop = Drop(Bits("LLLLLLLLLLLLLRLRLRLRLRLR"), clock);
        Assert.True(round.TryStart(100, clock.Now));
        var first = ResultOf(Run(drop, PlinkoNet.EncodeDrop(100, round.RoundId)));
        Assert.Equal(2000, first.Win);

        // The client request timed out before the first result event reached the player.
        clock.Now = 5.1;
        Assert.True(round.Cancel());
        Assert.True(round.TryStart(100, clock.Now));
        var second = ResultOf(Run(drop, PlinkoNet.EncodeDrop(100, round.RoundId)));
        Assert.NotEqual(first.RoundId, second.RoundId);
        Assert.Equal(50, second.Win);

        Assert.False(round.Accept(first, 5.2));
        Assert.Equal(PlinkoRound.Phase.Waiting, round.State);
        Assert.True(round.Accept(second, 5.3));
        Assert.False(round.Accept(second, 5.4));
        Assert.True(round.TryLand(9, false, out int win));
        Assert.Equal(50, win);
        Assert.False(round.TryLand(10, true, out _));
        Assert.True(round.TryStart(100, 11));
        Assert.False(round.Accept(second, 11.1));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(1, 3)]
    [InlineData(3, 1)]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    [InlineData(4, 1)]
    [InlineData(1, 4)]
    [InlineData(4, 2)]
    [InlineData(2, 4)]
    [InlineData(4, 3)]
    [InlineData(3, 4)]
    public void Handshake_explains_why_mixed_plinko_versions_cannot_play(int guestVersion, int hostVersion)
    {
        var guest = new HelloBody { Protocol = Protocol.Version, GameVersion = "0.4.7f12",
            Modules = { [PlinkoNet.ModuleId] = guestVersion } };
        var host = new ServerFacts(Protocol.Version, guest.GameVersion,
            new Dictionary<string, int> { [PlinkoNet.ModuleId] = hostVersion },
            new Dictionary<string, string> { [PlinkoNet.ModuleId] = PlinkoNet.DisplayName }, null);
        var reason = HandshakeRules.RejectReason(guest, host, false);
        Assert.NotNull(reason);
        Assert.Contains($"Plinko v{hostVersion}", reason);
        Assert.Contains($"sende v{guestVersion}", reason);
    }

    // ---- privacy ----

    [Fact] public void Outcome_never_carries_the_member_key()
    {
        var o = Run(Drop(Bits("LR"), new Clock()), EncodeDrop(10), member: "SECRETKEY123");
        Assert.DoesNotContain("SECRETKEY123", Assert.Single(o.ToSender).Data);
        var refused = Run(Drop(Bits("LR"), new Clock()), "x", member: "SECRETKEY123");
        Assert.DoesNotContain("SECRETKEY123", refused.Error);
    }

    // ---- small helpers for the board ----

    [Theory]
    [InlineData(0, "×20")] [InlineData(1, "×5")] [InlineData(2, "×2")] [InlineData(3, "×1,4")]
    [InlineData(4, "×1,1")] [InlineData(5, "×0,9")] [InlineData(6, "×0,5")] [InlineData(12, "×20")]
    [InlineData(-1, "")] [InlineData(13, "")]
    public void Multiplier_text_uses_a_turkish_decimal_comma(int slot, string text) =>
        Assert.Equal(text, PlinkoNet.MultiplierText(slot));

    [Theory]
    [InlineData(5, 10)] [InlineData(10, 10)] [InlineData(500, 500)] [InlineData(1000, 1000)] [InlineData(5000, 1000)]
    public void Clamp_keeps_a_bet_inside_the_limits(int bet, int expected) =>
        Assert.Equal(expected, PlinkoNet.ClampBet(bet, PlinkoNet.DefaultLimits));
}
