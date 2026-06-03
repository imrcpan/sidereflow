namespace SidereFlow.Media.Audio;

public interface IPcmProvider : IDisposable
{
    Pcm Format { get; }

    bool IsEndOfStream { get; }

    int Read(Span<byte> destination);
}
