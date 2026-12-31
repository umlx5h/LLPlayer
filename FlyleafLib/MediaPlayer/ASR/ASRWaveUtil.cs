namespace FlyleafLib.MediaPlayer.ASR;

#nullable enable

/// <summary>Processes the 16 kHz mono PCM16 WAV chunks produced by <see cref="AudioReader"/>.</summary>
internal static class ASRWaveUtil
{
    // AudioReader produces mono PCM16 with a canonical RIFF header.
    internal const int HeaderSize = 44;
    private const int Rate = 16000;

    internal static TimeSpan Duration(MemoryStream wave) =>
        TimeSpan.FromTicks((wave.Length - HeaderSize) / 2 * TimeSpan.TicksPerSecond / Rate);

    /// <summary>
    /// Copies a clipped interval into a reusable WAV stream and rewinds it for the recognizer.
    /// The output must be expandable and expose its buffer via <see cref="MemoryStream.GetBuffer"/>.
    /// </summary>
    internal static void Slice(MemoryStream wave, MemoryStream output, TimeSpan from, TimeSpan to)
    {
        long start = from.Ticks * Rate / TimeSpan.TicksPerSecond;
        long end = to.Ticks * Rate / TimeSpan.TicksPerSecond;
        wave.Position = HeaderSize + start * 2;
        output.SetLength(0);
        WriteWavHeader(output, Rate, 1);
        int bytes = checked((int)((end - start) * 2));
        // Whisper requires at least a second of input. SetLength zero-fills the tail.
        output.SetLength(HeaderSize + Math.Max(bytes, Rate * 2));
        wave.ReadExactly(output.GetBuffer(), HeaderSize, bytes);
        UpdateWavHeader(output);
    }

    internal static void WriteWavHeader(Stream stream, int sampleRate, int channels)
    {
        using BinaryWriter writer = new(stream, Encoding.UTF8, true);
        writer.Write(['R', 'I', 'F', 'F']);
        writer.Write(0); // placeholder for file size
        writer.Write(['W', 'A', 'V', 'E']);
        writer.Write(['f', 'm', 't', ' ']);
        writer.Write(16); // PCM header size
        writer.Write((short)1); // PCM format
        writer.Write((short)channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * 2); // Byte rate
        writer.Write((short)(channels * 2)); // Block align
        writer.Write((short)16); // Bits per sample
        writer.Write(['d', 'a', 't', 'a']);
        writer.Write(0); // placeholder for data size
    }

    internal static void UpdateWavHeader(Stream stream)
    {
        long fileSize = stream.Length;
        stream.Seek(4, SeekOrigin.Begin);
        stream.Write(BitConverter.GetBytes((int)(fileSize - 8)), 0, 4);
        stream.Seek(40, SeekOrigin.Begin);
        stream.Write(BitConverter.GetBytes((int)(fileSize - HeaderSize)), 0, 4);
        stream.Position = 0;
    }
}
