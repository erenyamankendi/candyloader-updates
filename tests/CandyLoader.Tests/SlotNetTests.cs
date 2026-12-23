using System;
using System.Linq;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class SlotNetTests
{
    private static readonly int[] Game = { 5, 10, 25, 50, 100 };

    [Fact] public void Encode_then_decode_gives_ladder()
    {
        Assert.True(SlotNet.TryDecode(SlotNet.Encode(5, 500000), out var v));
        Assert.NotNull(v);
        Assert.Equal(5, v!.Lowest);
        Assert.Equal(500000, v.Highest);
        Assert.Equal(BetLadder.Build(5, 500000), v.List);
    }

    [Fact] public void EncodeList_uses_first_and_last_as_limits()
    {
        Assert.True(SlotNet.TryDecode(SlotNet.EncodeList(Game), out var v));
        Assert.Equal(5, v!.Lowest);
        Assert.Equal(100, v.Highest);
        Assert.Equal(Game, v.List);
    }

    [Fact] public void Ladder_is_valid_for_the_host()
    {
        Assert.Null(SlotNet.Validate(SlotNet.Encode(10, 5000), Game));
        Assert.Null(SlotNet.Validate(SlotNet.Encode(10, 5000), null));
    }

    [Fact] public void Game_list_is_accepted_only_when_it_is_the_games_own()
    {
        Assert.Null(SlotNet.Validate(SlotNet.EncodeList(Game), Game));
        Assert.Equal("Geçersiz bahis listesi.", SlotNet.Validate(SlotNet.EncodeList(new[] { 5, 7, 100 }), Game));
        Assert.Equal("Geçersiz bahis listesi.", SlotNet.Validate(SlotNet.EncodeList(Game), null));
    }

    [Fact] public void Hand_made_list_is_rejected()
    {
        // Structurally fine, but not what BetLadder.Build gives for 10..100.
        Assert.Equal("Geçersiz bahis listesi.", SlotNet.Validate(SlotNet.EncodeList(new[] { 10, 33, 100 }), Game));
    }

    [Fact] public void Out_of_range_limits_are_rejected()
    {
        // Beyond 1..1,000,000 the structural check fails first, so the generic message is given.
        Assert.Equal("Geçersiz bahis listesi.", SlotNet.Validate("{\"Lowest\":1,\"Highest\":2000000,\"List\":[1,2000000]}", null));
        Assert.Equal("Geçersiz bahis listesi.", SlotNet.Validate("{\"Lowest\":0,\"Highest\":5,\"List\":[0,5]}", null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("{}")]
    [InlineData("{\"Lowest\":1,\"Highest\":2,\"List\":[2,1]}")]
    [InlineData("{\"Lowest\":1,\"Highest\":1,\"List\":[]}")]
    [InlineData("{\"Lowest\":1,\"Highest\":2,\"List\":null}")]
    [InlineData("{\"Lowest\":1,\"Highest\":2,\"List\":[1,1,2]}")]
    [InlineData("{\"Lowest\":1,\"Highest\":3,\"List\":[1,2]}")]
    [InlineData("{\"Lowest\":2,\"Highest\":3,\"List\":[1,3]}")]
    [InlineData("{\"Lowest\":0,\"Highest\":3,\"List\":[0,3]}")]
    [InlineData("{\"Lowest\":1,\"Highest\":1000001,\"List\":[1,1000001]}")]
    [InlineData("{\"Lowest\":1,\"Highest\":2,\"List\":[1,\"x\",2]}")]
    [InlineData("{\"Lowest\":1,\"Highest\":2,\"List\":[1,null,2]}")]
    [InlineData("{\"Lowest\":null,\"Highest\":2,\"List\":[1,2]}")]
    public void Malformed_values_fail_decode(string v)
    {
        Assert.False(SlotNet.TryDecode(v, out var decoded));
        Assert.Null(decoded);
    }

    [Fact] public void Too_many_steps_fail_decode()
    {
        var list = Enumerable.Range(1, BetLadder.MaxSteps + 1).ToArray();
        Assert.False(SlotNet.TryDecode(SlotNet.EncodeList(list), out _));
        var ok = Enumerable.Range(1, BetLadder.MaxSteps).ToArray();
        Assert.True(SlotNet.TryDecode(SlotNet.EncodeList(ok), out _));
    }

    [Fact] public void TryDecode_null_text_returns_false()
    {
        Assert.False(SlotNet.TryDecode(null!, out var v));
        Assert.Null(v);
    }

    [Theory]
    [InlineData(new[] { 10, 20, 50 }, new[] { 10, 25, 50, 100 }, 2, 2)]   // 50 stays 50
    [InlineData(new[] { 10, 20, 50 }, new[] { 5, 10, 25 }, 1, 2)]          // 20 -> nearest is 25 (distance 5)
    [InlineData(new[] { 10, 20 }, new[] { 10, 20 }, 9, 0)]                  // bad old index -> 0
    [InlineData(new[] { 10, 20 }, new[] { 10, 20 }, -1, 0)]
    public void Remap_keeps_amount_or_moves_to_nearest(int[] oldL, int[] newL, int oldI, int expected) =>
        Assert.Equal(expected, SlotNet.RemapIndex(oldL, newL, oldI));

    [Fact] public void Remap_with_empty_new_list_gives_zero() =>
        Assert.Equal(0, SlotNet.RemapIndex(new[] { 10, 20 }, Array.Empty<int>(), 1));

    [Fact] public void Guard_and_clamp()
    {
        Assert.Equal(4, SlotNet.GuardIndex(12, 5));
        Assert.Equal(0, SlotNet.GuardIndex(-1, 5));
        Assert.Equal(2, SlotNet.GuardIndex(2, 5));
        Assert.Equal(0, SlotNet.GuardIndex(3, 0));
        Assert.Equal(100, SlotNet.ClampSpin(999999, Game));
        Assert.Equal(5, SlotNet.ClampSpin(1, Game));
        Assert.Equal(25, SlotNet.ClampSpin(25, Game));
        Assert.Equal(77, SlotNet.ClampSpin(77, Array.Empty<int>()));
    }

    [Fact] public void Pending_index_applies_only_when_it_fits_the_new_list()
    {
        Assert.Equal(7, SlotNet.ResolvePending(7, 10));
        Assert.Equal(0, SlotNet.ResolvePending(0, 1));
        Assert.Null(SlotNet.ResolvePending(10, 10));
        Assert.Null(SlotNet.ResolvePending(-1, 10));
        Assert.Null(SlotNet.ResolvePending(0, 0));
    }

    [Fact] public void Module_describes_the_slot_bets_key()
    {
        var def = SlotNet.Encode(5, 500000);
        var spec = SlotNet.Module(def, () => Game);
        Assert.Equal("slot", spec.Id);
        Assert.Equal("Slot", spec.DisplayName);
        Assert.Equal(1, spec.Version);
        Assert.Empty(spec.Actions);
        var key = Assert.Single(spec.Keys);
        Assert.Equal("slot.bets", key.Key);
        Assert.Equal(def, key.DefaultValue);
        Assert.Equal(SlotNet.FeatureEditBets, key.EditFeature);
        Assert.Null(key.Validate(SlotNet.Encode(10, 5000)));
        Assert.Null(key.Validate(SlotNet.EncodeList(Game)));
        Assert.Equal("Geçersiz bahis listesi.", key.Validate("garbage"));
    }

    [Fact] public void Module_validator_asks_for_game_defaults_each_time()
    {
        int[]? current = null;
        var key = SlotNet.Module(SlotNet.Encode(5, 100), () => current).Keys[0];
        Assert.NotNull(key.Validate(SlotNet.EncodeList(Game)));
        current = Game;
        Assert.Null(key.Validate(SlotNet.EncodeList(Game)));
    }
}
