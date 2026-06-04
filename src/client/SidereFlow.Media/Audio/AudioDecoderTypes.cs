using FFmpeg.AutoGen;

namespace SidereFlow.Media.Audio;

internal readonly record struct AudioDecoderOutputFormat(
    int SampleRate,
    int Channels,
    AVSampleFormat SampleFormat,
    int BytesPerSample)
{
    public int BlockAlign => Channels * BytesPerSample;
}

internal readonly record struct AudioDecoderChunk(
    byte[] Buffer,
    int Offset,
    int Length,
    bool IsEndOfStream)
{
    public ReadOnlyMemory<byte> Memory => Buffer.AsMemory(Offset, Length);

    public static AudioDecoderChunk EndOfStream { get; } = new(Array.Empty<byte>(), 0, 0, true);
}
