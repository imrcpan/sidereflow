using FFmpeg.AutoGen;

namespace SidereFlow.Media.Audio;

public sealed class AudioDecoderExample2 : IDisposable
{
    private readonly AudioDecoderPullReader reader;
    private byte[] readBuffer;
    private bool disposed;

    public AudioDecoderExample2(
        string filepath,
        int outputSampleRate = 48000,
        int outputChannels = 2,
        AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,
        int initialFramesPerRead = 4096,
        string? ffmpegRootPath = null)
    {
        reader = new AudioDecoderPullReader(
            filepath,
            outputSampleRate,
            outputChannels,
            outputSampleFormat,
            ffmpegRootPath);

        if (initialFramesPerRead <= 0)
            throw new ArgumentOutOfRangeException(nameof(initialFramesPerRead));

        readBuffer = new byte[checked(initialFramesPerRead * OutputFormat.BlockAlign)];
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

        EnsureBufferCapacity(requestedBytes);
        var bytesRead = reader.ReadInto(readBuffer.AsSpan(0, requestedBytes));

        if (bytesRead == 0 && IsEndOfStream)
            return AudioDecoderChunk.EndOfStream;

        return new AudioDecoderChunk(readBuffer, 0, bytesRead, IsEndOfStream);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        readBuffer = Array.Empty<byte>();
        reader.Dispose();
        GC.SuppressFinalize(this);
    }

    private void EnsureBufferCapacity(int requestedBytes)
    {
        if (readBuffer.Length >= requestedBytes)
            return;

        readBuffer = new byte[requestedBytes];
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderExample2));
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
