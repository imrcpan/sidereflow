namespace SidereFlow.Effects;

internal interface IEffectComponent
{
    public void ProcessAligned(Span<byte> dest, int desiredTimeoutMs);
    public void Seek(TimeSpan time);
}
