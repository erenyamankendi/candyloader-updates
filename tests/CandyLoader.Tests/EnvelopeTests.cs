using System.Linq;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class EnvelopeTests
{
    [Fact] public void Small_message_is_one_chunk_and_round_trips()
    {
        var m = new NetMessage(Dir.ToServer, MsgType.Hello, 7, "{\"a\":\"x|y\"}");
        var chunks = Envelope.Encode(m);
        Assert.Single(chunks);
        Assert.StartsWith("cn1|S|Hello|7|1/1|", chunks[0]);
        Assert.Equal(m, new ChunkAssembler().Accept("c1", chunks[0], 0));
    }

    [Fact] public void Large_body_splits_and_reassembles_in_any_order()
    {
        var m = new NetMessage(Dir.ToClient, MsgType.Welcome, 3, new string('x', 2500));
        var chunks = Envelope.Encode(m, 900);
        Assert.Equal(3, chunks.Count);
        var asm = new ChunkAssembler();
        Assert.Null(asm.Accept("h", chunks[2], 0));
        Assert.Null(asm.Accept("h", chunks[0], 0));
        Assert.Equal(m, asm.Accept("h", chunks[1], 0));
    }

    [Theory]
    [InlineData("cn1|S|Hello|1|1/1")]           // too few fields
    [InlineData("cn1|X|Hello|1|1/1|{}")]         // bad direction
    [InlineData("cn1|S|Nope|1|1/1|{}")]          // unknown type
    [InlineData("cn1|S|Hello|1|2/1|{}")]         // part > total
    [InlineData("cn1|S|Hello|1|1/999|{}")]       // total > maxParts
    [InlineData("cn2|S|Hello|1|1/1|{}")]         // other protocol prefix
    [InlineData("")]
    public void Malformed_chunks_are_ignored(string chunk) =>
        Assert.Null(new ChunkAssembler().Accept("c1", chunk, 0));

    [Fact] public void Parts_from_different_senders_do_not_mix()
    {
        var m = new NetMessage(Dir.ToClient, MsgType.State, 1, new string('y', 1000));
        var chunks = Envelope.Encode(m, 600);
        Assert.Equal(2, chunks.Count);
        var asm = new ChunkAssembler();
        Assert.Null(asm.Accept("a", chunks[0], 0));
        Assert.Null(asm.Accept("b", chunks[1], 0));
    }

    [Fact] public void Stale_partial_message_is_dropped_after_30_seconds()
    {
        var m = new NetMessage(Dir.ToClient, MsgType.State, 1, new string('y', 1000));
        var chunks = Envelope.Encode(m, 600);
        var asm = new ChunkAssembler();
        Assert.Null(asm.Accept("a", chunks[0], 0));
        Assert.Null(asm.Accept("a", chunks[1], 31));
    }

    [Fact] public void IsOurs_matches_prefix_only()
    {
        Assert.True(Envelope.IsOurs("candynet")); Assert.False(Envelope.IsOurs("CandyNet")); Assert.False(Envelope.IsOurs(null));
    }

    [Fact] public void Empty_body_is_one_chunk_and_round_trips()
    {
        var m = new NetMessage(Dir.ToServer, MsgType.Ping, 0, "");
        var chunks = Envelope.Encode(m);
        Assert.Single(chunks);
        Assert.Equal(m, new ChunkAssembler().Accept("c", chunks[0], 0));
    }

    [Fact] public void Slices_never_exceed_chunk_size_and_keep_pipes()
    {
        var body = string.Concat(Enumerable.Repeat("a|b", 1000));
        var m = new NetMessage(Dir.ToClient, MsgType.Event, 12, body);
        var chunks = Envelope.Encode(m, 100);
        Assert.Equal(30, chunks.Count);
        Assert.All(chunks, c => Assert.True(c.Length - c.IndexOf("|", c.IndexOf("/") ) - 1 <= 100));
        var asm = new ChunkAssembler();
        NetMessage? got = null;
        foreach (var c in chunks) got = asm.Accept("h", c, 0);
        Assert.Equal(m, got);
    }

    [Fact] public void Forget_drops_partial_message_of_that_sender()
    {
        var m = new NetMessage(Dir.ToClient, MsgType.State, 1, new string('y', 1000));
        var chunks = Envelope.Encode(m, 600);
        var asm = new ChunkAssembler();
        Assert.Null(asm.Accept("a", chunks[0], 0));
        asm.Forget("a");
        Assert.Null(asm.Accept("a", chunks[1], 1));
    }

    [Fact] public void Conflicting_total_for_same_message_is_ignored()
    {
        var asm = new ChunkAssembler();
        Assert.Null(asm.Accept("a", "cn1|S|Hello|1|1/2|ab", 0));
        Assert.Null(asm.Accept("a", "cn1|S|Hello|1|2/3|cd", 0));
    }

    [Fact] public void Non_numeric_seq_or_part_is_ignored()
    {
        var asm = new ChunkAssembler();
        Assert.Null(asm.Accept("a", "cn1|S|Hello|x|1/1|{}", 0));
        Assert.Null(asm.Accept("a", "cn1|S|Hello|1|a/1|{}", 0));
        Assert.Null(asm.Accept("a", "cn1|S|Hello|1|0/1|{}", 0));
        Assert.Null(asm.Accept("a", null!, 0));
    }

    [Fact] public void A_sender_with_16_partial_messages_gets_no_seventeenth()
    {
        var asm = new ChunkAssembler();
        for (int seq = 1; seq <= 16; seq++) Assert.Null(asm.Accept("a", $"cn1|S|State|{seq}|1/2|x", 0));

        Assert.Null(asm.Accept("a", "cn1|S|State|17|1/2|x", 0));     // dropped: 16 already waiting
        Assert.Null(asm.Accept("a", "cn1|S|State|17|2/2|y", 0));     // so it never completes

        Assert.Null(asm.Accept("b", "cn1|S|State|1|1/2|x", 0));      // another sender has its own 16
        Assert.Equal(new NetMessage(Dir.ToServer, MsgType.State, 1, "xy"), asm.Accept("b", "cn1|S|State|1|2/2|y", 0));

        Assert.Equal(new NetMessage(Dir.ToServer, MsgType.State, 16, "xy"), asm.Accept("a", "cn1|S|State|16|2/2|y", 0));
        Assert.Null(asm.Accept("a", "cn1|S|State|18|1/2|x", 0));     // one slot free again
        Assert.Equal(new NetMessage(Dir.ToServer, MsgType.State, 18, "xy"), asm.Accept("a", "cn1|S|State|18|2/2|y", 0));
    }

    [Fact] public void Encoded_chunks_stay_well_under_the_receivers_size_limit()
    {
        Assert.Equal(2000, Envelope.MaxChunkChars);
        var m = new NetMessage(Dir.ToClient, MsgType.Welcome, long.MaxValue, new string('x', 64 * Envelope.DefaultChunkChars));
        var chunks = Envelope.Encode(m);
        Assert.Equal(64, chunks.Count);
        Assert.All(chunks, c => Assert.True(c.Length <= Envelope.MaxChunkChars));
    }

    [Fact] public void Duplicate_part_does_not_complete_message()
    {
        var m = new NetMessage(Dir.ToClient, MsgType.State, 1, new string('y', 1000));
        var chunks = Envelope.Encode(m, 600);
        var asm = new ChunkAssembler();
        Assert.Null(asm.Accept("a", chunks[0], 0));
        Assert.Null(asm.Accept("a", chunks[0], 0));
        Assert.Equal(m, asm.Accept("a", chunks[1], 0));
    }
}
