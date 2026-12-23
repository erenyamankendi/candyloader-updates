using System.Buffers.Binary;
using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public sealed class StudioPcmTests
{
    private static byte[] Wave(bool metadata = false)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write((ushort)2);
        writer.Write(48000);
        writer.Write(192000);
        writer.Write((ushort)4);
        writer.Write((ushort)16);
        if (metadata)
        {
            writer.Write("JUNK"u8);
            writer.Write(3);
            writer.Write(new byte[] { 1, 2, 3, 0 });
        }
        writer.Write("data"u8);
        writer.Write(8);
        foreach (short sample in new short[] { -32768, 32767, 0, -16384 }) writer.Write(sample);
        byte[] bytes = buffer.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        return bytes;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Preserves_stereo_order_and_signed_range_with_optional_padding(bool metadata)
    {
        Assert.True(StudioPcm.TryDecode(Wave(metadata), out var samples));
        Assert.Equal(new[] { -1f, 32767f / 32768f, 0f, -0.5f }, samples);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(22)]
    [InlineData(24)]
    [InlineData(28)]
    [InlineData(32)]
    [InlineData(34)]
    [InlineData(36)]
    [InlineData(40)]
    public void Rejects_corrupt_headers_without_partial_audio(int offset)
    {
        var bytes = Wave();
        bytes[offset] ^= 0xff;
        Assert.False(StudioPcm.TryDecode(bytes, out var samples));
        Assert.Empty(samples);
    }

    [Fact]
    public void Rejects_truncation_overflow_and_incomplete_frames()
    {
        var bytes = Wave();
        for (int i = 0; i < bytes.Length; i++)
            Assert.False(StudioPcm.TryDecode(bytes.AsSpan(0, i), out _));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), uint.MaxValue);
        Assert.False(StudioPcm.TryDecode(bytes, out _));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), 6);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 10);
        Assert.False(StudioPcm.TryDecode(bytes.AsSpan(0, bytes.Length - 2), out _));
    }
}
