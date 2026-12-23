using CandyLoader.Logic;
using System.Buffers.Binary;

namespace CandyLoader;

/// <summary>One fixed embedded score. The short-effect decoder retains its own four-second limit.</summary>
internal static class StudioTrack
{
    internal const string Resource = "CandyStudio.Music.Orbit.wav";
    internal const int Frames = 48 * StudioPcm.Rate;
    private const int FrameBytes = StudioPcm.Channels * sizeof(short);
    private const int DataBytes = Frames * FrameBytes;

    // Accept just the canonical 44-byte PCM16 stereo header, with no optional chunks.
    internal static void Verify(Stream stream)
    {
        if (stream.Length != DataBytes + 44 || stream.Position != 0) throw new InvalidDataException();
        Span<byte> header = stackalloc byte[44];
        Fill(stream, header);
        if (!header[..4].SequenceEqual("RIFF"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != DataBytes + 36 ||
            !header[8..16].SequenceEqual("WAVEfmt "u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[16..]) != 16 ||
            BinaryPrimitives.ReadUInt16LittleEndian(header[20..]) != 1 ||
            BinaryPrimitives.ReadUInt16LittleEndian(header[22..]) != StudioPcm.Channels ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[24..]) != StudioPcm.Rate ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[28..]) != StudioPcm.Rate * FrameBytes ||
            BinaryPrimitives.ReadUInt16LittleEndian(header[32..]) != FrameBytes ||
            BinaryPrimitives.ReadUInt16LittleEndian(header[34..]) != 16 ||
            !header[36..40].SequenceEqual("data"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[40..]) != DataBytes)
            throw new InvalidDataException();
    }

    internal static void Upload(Stream stream, Func<float[], int, bool> setData)
    {
        // A one-second working set. Unity's offset is in frames per channel.
        var pcm = new byte[StudioPcm.Rate * FrameBytes];
        var block = new float[StudioPcm.Rate * StudioPcm.Channels];
        for (int frame = 0; frame < Frames; frame += StudioPcm.Rate)
        {
            Fill(stream, pcm);
            for (int i = 0; i < block.Length; i++)
                block[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(i * 2)) / 32768f;
            if (!setData(block, frame)) throw new InvalidDataException();
        }
    }

    private static void Fill(Stream stream, Span<byte> target)
    {
        while (!target.IsEmpty)
        {
            int read = stream.Read(target);
            if (read <= 0) throw new EndOfStreamException();
            target = target[read..];
        }
    }
}
