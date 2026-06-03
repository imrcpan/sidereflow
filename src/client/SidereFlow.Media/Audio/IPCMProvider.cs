namespace SidereFlow.Media.Audio;

public interface IPCMProvider : IDisposable
{
    PCM Format { get; }

    bool IsEndOfStream { get; }

    int Read(Span<byte> destination);
}
