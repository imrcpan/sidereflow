namespace SidereFlow.Media.Audio;

public readonly record struct PcmFormat(
    int SampleRate,
    int Channels,
    PcmSampleFormat SampleFormat,
    bool IsInterleaved = true)
{
    public int BytesPerSample => SampleFormat switch
    {
        PcmSampleFormat.U8 => 1,
        PcmSampleFormat.S16 => 2,
        PcmSampleFormat.S24 => 3,
        PcmSampleFormat.S32 => 4,
        PcmSampleFormat.F32 => 4,
        PcmSampleFormat.F64 => 8,
        _ => 0,
    };

    public int BlockAlign => Channels * BytesPerSample;

    public void Validate()
    {
        if (SampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(SampleRate));

        if (Channels <= 0 || Channels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(Channels));

        if (SampleFormat == PcmSampleFormat.Unknown || BytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(SampleFormat));
    }
}

public enum PcmSampleFormat
{
    Unknown = 0,
    U8,
    S16,
    S24,
    S32,
    F32,
    F64,
}

public interface IPcmProvider : IDisposable
{
    PcmFormat Format { get; }

    bool IsEndOfStream { get; }

    int Read(Span<byte> destination);
}
