using FFmpeg.AutoGen;

namespace SidereFlow.Media.Audio;

public readonly record struct AudioDecoderOutputFormat(
    int SampleRate,
    int Channels,
    AVSampleFormat SampleFormat,
    int BytesPerSample)
{
    public int BlockAlign => Channels * BytesPerSample;
}

public readonly record struct AudioDecoderChunk(
    byte[] Buffer,
    int Offset,
    int Length,
    bool IsEndOfStream)
{
    public ReadOnlyMemory<byte> Memory => Buffer.AsMemory(Offset, Length);

    public static AudioDecoderChunk EndOfStream { get; } = new(Array.Empty<byte>(), 0, 0, true);
}

public sealed class AudioDecoderExample : IDisposable
{
    private readonly AudioDecoderPullReader reader;
    private bool disposed;

    public AudioDecoderExample(
        string filepath,
        int outputSampleRate = 48000,
        int outputChannels = 2,
        AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,
        string? ffmpegRootPath = null)
    {
        reader = new AudioDecoderPullReader(
            filepath,
            outputSampleRate,
            outputChannels,
            outputSampleFormat,
            ffmpegRootPath);
    }

    public AudioDecoderOutputFormat OutputFormat => reader.OutputFormat;

    public bool IsEndOfStream => reader.IsEndOfStream;

    public AudioDecoderChunk ReadFrames(int requestedFrames)
    {
        if (requestedFrames <= 0)
            throw new ArgumentOutOfRangeException(nameof(requestedFrames));

        return ReadBytes(checked(requestedFrames * OutputFormat.BlockAlign));
    }

    public AudioDecoderChunk ReadBytes(int requestedBytes)
    {
        ThrowIfDisposed();
        ValidateRequestSize(requestedBytes);

        if (IsEndOfStream)
            return AudioDecoderChunk.EndOfStream;

        var buffer = new byte[requestedBytes];
        var bytesRead = reader.ReadInto(buffer);

        if (bytesRead == 0 && IsEndOfStream)
            return AudioDecoderChunk.EndOfStream;

        if (bytesRead != buffer.Length)
            Array.Resize(ref buffer, bytesRead);

        return new AudioDecoderChunk(buffer, 0, bytesRead, IsEndOfStream);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        reader.Dispose();
        GC.SuppressFinalize(this);
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderExample));
    }

    private void ValidateRequestSize(int requestedBytes)
    {
        if (requestedBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(requestedBytes));
        if (requestedBytes % OutputFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Requested bytes must align with block size {OutputFormat.BlockAlign}.",
                nameof(requestedBytes));
    }
}
