namespace SidereFlow.Media.Tests.FFmpeg;

internal static class WaveTestFileFactory
{
    public static string CreatePcm16Wave(
        string path,
        int sampleRate,
        int channels,
        TimeSpan duration,
        double frequencyHz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channels);
        if (duration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration));
        if (frequencyHz <= 0)
            throw new ArgumentOutOfRangeException(nameof(frequencyHz));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        const short bitsPerSample = 16;
        var sampleCount = (int)Math.Round(sampleRate * duration.TotalSeconds, MidpointRounding.AwayFromZero);
        var bytesPerSample = bitsPerSample / 8;
        var blockAlign = channels * bytesPerSample;
        var byteRate = sampleRate * blockAlign;
        var dataSize = sampleCount * blockAlign;
        var amplitude = short.MaxValue * 0.35;

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + dataSize);
        writer.Write("WAVE"u8.ToArray());
        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write((short)blockAlign);
        writer.Write(bitsPerSample);
        writer.Write("data"u8.ToArray());
        writer.Write(dataSize);

        for (var index = 0; index < sampleCount; index++)
        {
            var angle = 2.0 * Math.PI * frequencyHz * index / sampleRate;
            var baseSample = (short)Math.Round(Math.Sin(angle) * amplitude, MidpointRounding.AwayFromZero);

            for (var channel = 0; channel < channels; channel++)
            {
                var sample = channel % 2 == 0
                    ? baseSample
                    : (short)-baseSample;
                writer.Write(sample);
            }
        }

        return path;
    }
}
