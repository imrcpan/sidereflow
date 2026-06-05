using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal class AudioDecoder : IPcmProvider
{
    private readonly AudioDecoderCore core;
    private readonly Lock lockObj = new();
    private byte[] readBuffer;
    private bool disposed;

    public AudioDecoder(
            string filepath,
            int outputSampleRate = 48000,
            int outputChannels = 2,
            AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,
            int initBufferFrames = 4096)
    {
        core = new AudioDecoderCore(
            filepath,
            outputSampleRate,
            outputChannels,
            outputSampleFormat);

        if (initBufferFrames <= 0)
            throw new ArgumentOutOfRangeException(nameof(initBufferFrames));

        readBuffer = new byte[checked(initBufferFrames * OutputFormat.BlockAlign)];
    }

    public AudioDecoderOutputFormat OutputFormat => core.OutputFormat;

    public PcmFormat Format => new(
        OutputFormat.SampleRate,
        OutputFormat.Channels,
        FFmpegPcmMapper.ToPcmSampleFormat(OutputFormat.SampleFormat));

    public bool IsEndOfStream
    {
        get
        {
            lock (lockObj)
            {
                ThrowIfDisposed();
                return core.IsEndOfStream;
            }
        }
    }

    public AudioDecoderChunk ReadFrames(int requestedFrames)
    {
        return ReadBytes(checked(requestedFrames * OutputFormat.BlockAlign));
    }

    public AudioDecoderChunk ReadBytes(int requestedBytes)
    {
        lock (lockObj)
        {
            ThrowIfDisposed();

            if (requestedBytes <= 0)
                throw new ArgumentOutOfRangeException(nameof(requestedBytes));

            if (core.IsEndOfStream)
                return AudioDecoderChunk.EndOfStream;

            if (readBuffer.Length < requestedBytes)
                readBuffer = new byte[requestedBytes];

            var bytesRead = core.ReadInto(readBuffer.AsSpan(0, requestedBytes));

            if (bytesRead == 0 && core.IsEndOfStream)
                return AudioDecoderChunk.EndOfStream;

            return new AudioDecoderChunk(readBuffer, 0, bytesRead, core.IsEndOfStream);
        }
    }

    public int Read(Span<byte> destination)
    {
        lock (lockObj)
        {
            ThrowIfDisposed();
            return core.ReadInto(destination);
        }
    }

    public TimeSpan GetTotalTime()
    {
        lock (lockObj)
        {
            ThrowIfDisposed();
            return core.TotalTime;
        }
    }

    public TimeSpan Seek(TimeSpan position)
    {
        lock (lockObj)
        {
            ThrowIfDisposed();
            return core.Seek(position);
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        readBuffer = [];
        core.Dispose();
        GC.SuppressFinalize(this);
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoder));
    }
}
