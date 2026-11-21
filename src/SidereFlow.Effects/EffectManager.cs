using SidereFlow.Effects.Components;
using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;

namespace SidereFlow.Effects;

internal readonly record struct AudioFormat(
    int SampleRate,
    int Channels,
    int BytesPerSample)
{
    public int BlockAlign => Channels * BytesPerSample;
}

// Require F32 format.
public class EffectManager
{
    public EffectConfig Config { get; } = new();

    private const int bytesPerSample = 4;
    private readonly AudioFormat format;

    private static readonly Logger logger = Logger.GetDefault();

    public EffectManager(
        int sampleRate,
        int channels)
    {
        format = new AudioFormat(sampleRate, channels, bytesPerSample);
    }

    private Spectrum? spectrum = null;
    public Spectrum? Spectrum => spectrum;

    public void SpectrumOpen()
    {
        if (spectrum == null)
            spectrum = new Spectrum(format);
    }

    public void SpectrumDispose()
    {
        spectrum = null;
    }

    private readonly PerfItem perfProcessAligned = PerfMeasurer.Get(
        "SidereFlow.Effects.EffectManager.ProcessAligned");

    public void ProcessAligned(Span<byte> dest)
    {
        perfProcessAligned.Start();
        var start = DateTimeOffset.UtcNow;
        if (dest.Length % format.BlockAlign != 0)
            throw new Exception(
                $"EffectManager Error: Incoming data length {dest.Length} is not aligned to {format.BlockAlign}.");
        spectrum?.ProcessAligned(dest, 50);
        var complete = DateTimeOffset.UtcNow;
        var usageMs = (complete - start).TotalMilliseconds;
        if (usageMs > 100)
            logger.Warn($"EffectManager: Process data use too much time. Usage {usageMs:F1} ms.");
        perfProcessAligned.End();
    }

    public void Seek(TimeSpan time)
    {
        spectrum?.Seek(time);
    }
}
