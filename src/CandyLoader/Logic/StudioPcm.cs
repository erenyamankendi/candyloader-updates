using System.Buffers.Binary;

namespace CandyLoader.Logic;

/// <summary>Decode only the short, stereo PCM16 clips shipped with the board.</summary>
internal static class StudioPcm
{
    internal const int Rate = 48000;
    internal const int Channels = 2;
    private const int FrameSize = Channels * sizeof(short);
    private const int MaxData = Rate * FrameSize * 4;
    internal const int MaxBytes = MaxData + 4096;

    internal static bool TryDecode(ReadOnlySpan<byte> file, out float[] samples)
    {
        samples = Array.Empty<float>();
        if (file.Length is < 44 or > MaxBytes || !file.StartsWith("RIFF"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(file[4..]) != file.Length - 8 ||
            !file[8..].StartsWith("WAVE"u8)) return false;

        bool format = false;
        ReadOnlySpan<byte> data = default;
        for (var rest = file[12..]; !rest.IsEmpty;)
        {
            if (rest.Length < 8) return false;
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]);
            if (size > rest.Length - 8) return false;
            int next = 8 + (int)size + (int)(size & 1); // odd chunks are padded to an even size
            if (next > rest.Length) return false;
            var payload = rest.Slice(8, (int)size);
            if (rest.StartsWith("fmt "u8))
            {
                if (format || size < 16 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(payload) != 1 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(payload[2..]) != Channels ||
                    BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]) != Rate ||
                    BinaryPrimitives.ReadUInt32LittleEndian(payload[8..]) != Rate * FrameSize ||
                    BinaryPrimitives.ReadUInt16LittleEndian(payload[12..]) != FrameSize ||
                    BinaryPrimitives.ReadUInt16LittleEndian(payload[14..]) != 16) return false;
                format = true;
            }
            else if (rest.StartsWith("data"u8))
            {
                if (!format || !data.IsEmpty || size is 0 or > MaxData || size % FrameSize != 0) return false;
                data = payload;
            }
            rest = rest[next..];
        }

        if (data.IsEmpty) return false;
        samples = new float[data.Length / sizeof(short)];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(data[(2 * i)..]) / 32768f;
        return true;
    }
}
