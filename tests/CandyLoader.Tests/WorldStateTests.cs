using System.Linq;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class WorldStateTests
{
    [Fact] public void Revisions_increase_and_unchanged_value_is_not_a_change()
    {
        var w = new WorldState();
        Assert.Equal(1, w.Set("slot.bets", "a").Entry.Rev);
        var again = w.Set("slot.bets", "a"); Assert.False(again.Changed); Assert.Equal(1, again.Entry.Rev);
        Assert.Equal(2, w.Set("slot.bets", "b").Entry.Rev);
    }

    [Fact] public void Client_view_ignores_stale_and_equal_revisions()
    {
        var v = new ClientStateView();
        Assert.True(v.Apply(new("k", 5, "new"))); Assert.False(v.Apply(new("k", 4, "old"))); Assert.False(v.Apply(new("k", 5, "dup")));
        Assert.Equal("new", v.Value("k"));
        v.Clear();
        Assert.Null(v.Value("k"));
        Assert.True(v.Apply(new("k", 1, "fresh")));
    }

    [Fact] public void Unknown_key_becomes_new_player_and_known_manager_keeps_role()
    {
        var m = new MemberRegistry();
        var a = m.Admit(null, "Ahmet", "7656", () => "k1"); Assert.Equal(Role.Player, a.Role);
        Assert.True(m.TrySetRole("k1", Role.Manager));
        var back = m.Admit("k1", "Ahmet2", "7657", () => "x");
        Assert.Equal(Role.Manager, back.Role);
        Assert.Equal("Ahmet2", back.Name);
        Assert.Equal("7657", back.PlayerCode);
        Assert.Equal("k2", m.Admit("forged", "Eve", "1", () => "k2").Key);
        Assert.False(m.TrySetRole("k1", Role.Owner));
        Assert.False(m.TrySetRole("nope", Role.Manager));
        Assert.Equal(Role.Player, m.RoleOf("nope"));
        Assert.Equal(Role.Player, m.RoleOf(null));
        Assert.Equal(Role.Manager, m.RoleOf("k1"));
        Assert.Equal(2, m.All.Count);
    }

    [Fact] public void Empty_or_whitespace_key_is_unknown()
    {
        var m = new MemberRegistry();
        Assert.Equal("a", m.Admit("", "A", "1", () => "a").Key);
        Assert.Equal("b", m.Admit("  ", "B", "2", () => "b").Key);
        Assert.Equal(2, m.All.Count);
    }

    [Fact] public void Snapshot_is_ordered_by_ordinal_key()
    {
        var w = new WorldState();
        w.Set("b", "1"); w.Set("B", "1"); w.Set("a", "1");
        Assert.Equal(new[] { "B", "a", "b" }, w.Snapshot().Select(e => e.Key).ToArray());
    }

    [Fact] public void World_file_round_trip_keeps_revisions_and_roles()
    {
        var w = new WorldState(); w.Set("k", "v1"); w.Set("k", "v2");
        var m = new MemberRegistry();
        m.Admit(null, "Ahmet", "7656", () => "mk1"); m.TrySetRole("mk1", Role.Manager);
        var json = WorldFile.Serialize(w, m);
        Assert.True(WorldFile.TryDeserialize(json, out var w2, out var m2));
        Assert.Equal(2, w2.Get("k")!.Rev);
        Assert.Equal("v2", w2.Get("k")!.Value);
        Assert.Equal(Role.Manager, m2.RoleOf("mk1"));
        Assert.Equal("Ahmet", m2.All.Single().Name);
        var next = w2.Set("k", "v3");
        Assert.Equal(3, next.Entry.Rev);
        Assert.True(next.Changed);
    }

    [Fact] public void Corrupt_world_file_is_rejected()
    {
        Assert.False(WorldFile.TryDeserialize("{", out var s, out var m));
        Assert.Empty(s.Snapshot()); Assert.Empty(m.All);
        Assert.False(WorldFile.TryDeserialize("", out _, out _));
        Assert.False(WorldFile.TryDeserialize("null", out _, out _));
        Assert.False(WorldFile.TryDeserialize("[1,2]", out _, out _));
    }

    [Fact] public void Hand_edited_nulls_are_skipped_not_fatal()
    {
        const string json = "{\"State\":[null,{\"Key\":null,\"Rev\":3,\"Value\":\"x\"},{\"Key\":\"ok\",\"Rev\":4,\"Value\":null},{\"Key\":\"fine\",\"Rev\":2,\"Value\":\"v\"}]," +
                            "\"Members\":[null,{\"Key\":null,\"Role\":\"Manager\",\"Name\":\"n\",\"PlayerCode\":\"c\"},{\"Key\":\"m1\",\"Role\":\"Manager\",\"Name\":null,\"PlayerCode\":null}]}";
        Assert.True(WorldFile.TryDeserialize(json, out var s, out var m));
        Assert.Equal("v", s.Get("fine")!.Value);
        Assert.Equal(2, s.Get("fine")!.Rev);
        Assert.Equal("", s.Get("ok")!.Value);
        Assert.Null(s.Get("x"));
        Assert.Equal(Role.Manager, m.RoleOf("m1"));
        Assert.Equal("", m.All.Single().Name);

        Assert.True(WorldFile.TryDeserialize("{\"State\":null,\"Members\":null}", out var s2, out var m2));
        Assert.Empty(s2.Snapshot()); Assert.Empty(m2.All);
        Assert.True(WorldFile.TryDeserialize("{}", out _, out _));
    }

    [Fact] public void Owner_role_in_a_world_file_is_not_trusted()
    {
        const string json = "{\"Members\":[{\"Key\":\"m1\",\"Role\":\"Owner\",\"Name\":\"n\",\"PlayerCode\":\"c\"}]}";
        Assert.True(WorldFile.TryDeserialize(json, out _, out var m));
        Assert.Equal(Role.Player, m.RoleOf("m1"));
    }

    [Fact] public void Same_save_folder_gives_same_name_regardless_of_case_and_trailing_slash() =>
        Assert.Equal(WorldFile.NameFor(@"C:\S\SaveGame_1"), WorldFile.NameFor(@"c:\s\savegame_1\"));

    [Fact] public void Name_has_folder_and_hash_and_falls_back_to_world()
    {
        Assert.Matches("^savegame_1_[0-9a-f]{8}\\.json$", WorldFile.NameFor("/x/y/SaveGame_1"));
        Assert.Matches("^world_[0-9a-f]{8}\\.json$", WorldFile.NameFor(""));
        Assert.Matches("^world_[0-9a-f]{8}\\.json$", WorldFile.NameFor("/"));
        Assert.NotEqual(WorldFile.NameFor("/a/Save"), WorldFile.NameFor("/b/Save"));
    }

    [Fact] public void Keys_have_expected_shape()
    {
        Assert.Matches("^[0-9a-f]{32}$", Keys.NewMemberKey()); Assert.Matches("^[0-9]{6}$", Keys.NewInvitePassword());
        Assert.NotEqual(Keys.NewMemberKey(), Keys.NewMemberKey());
    }
}
