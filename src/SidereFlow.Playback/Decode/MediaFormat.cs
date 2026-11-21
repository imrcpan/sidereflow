namespace SidereFlow.Playback.Decode;

public readonly record struct Rational(
    int Num,
    int Den);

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

// PCM memory layout must be interleaved.
// SampleRate is in Hz.
public readonly record struct PcmFormat(
    int SampleRate,
    int Channels,
    PcmSampleFormat SampleFormat)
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
    public double BytesPerMs => (double)(BlockAlign * SampleRate) / 1000;
}

public readonly record struct VideoFormat(
    int Width,
    int Height,
    Rational FrameRate);
