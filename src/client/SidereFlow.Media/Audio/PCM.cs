namespace SidereFlow.Media.Audio;

public readonly record struct PCM(
    int SampleRate,
    int Channels,
    PCMSampleFormat SampleFormat,
    bool IsInterleaved = true)
{
    public int BytesPerSample => SampleFormat switch
    {
        PCMSampleFormat.U8 => 1,
        PCMSampleFormat.S16 => 2,
        PCMSampleFormat.S24 => 3,
        PCMSampleFormat.S32 => 4,
        PCMSampleFormat.F32 => 4,
        PCMSampleFormat.F64 => 8,
        _ => 0,
    };

    public int BlockAlign => Channels * BytesPerSample;

    public void Validate()
    {
        if (SampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(SampleRate));

        if (Channels <= 0 || Channels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(Channels));

        if (SampleFormat == PCMSampleFormat.Unknown || BytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(SampleFormat));
    }
}
