using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal class AudioDecoder : IPcmProvider
{
    private readonly AudioDecoderCore reader;
    private byte[] readBuffer;
    private bool disposed;

    public AudioDecoder(
            string filepath,
            int outputSampleRate = 48000,
            int outputChannels = 2,
            AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,
            int initBufferFrames = 4096,
            string? ffmpegRootPath = null)
        // TODO:
        // fix: remove ffmpegRootPath, use fixed path
    {
        reader = new AudioDecoderCore(
            filepath,
            outputSampleRate,
            outputChannels,
            outputSampleFormat,
            ffmpegRootPath);

        if (initBufferFrames <= 0)
            throw new ArgumentOutOfRangeException(nameof(initBufferFrames));

        readBuffer = new byte[checked(initBufferFrames * OutputFormat.BlockAlign)];
    }

    public AudioDecoderOutputFormat OutputFormat => reader.OutputFormat;

    public PcmFormat Format => new(
        OutputFormat.SampleRate,
        OutputFormat.Channels,
        FFmpegPcmMapper.ToPcmSampleFormat(OutputFormat.SampleFormat));

    public bool IsEndOfStream => reader.IsEndOfStream;

    public AudioDecoderChunk ReadFrames(int requestedFrames)
    {
        return ReadBytes(checked(requestedFrames * OutputFormat.BlockAlign));
    }

    public AudioDecoderChunk ReadBytes(int requestedBytes)
    {
        if (requestedBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(requestedBytes));

        if (IsEndOfStream)
            return AudioDecoderChunk.EndOfStream;

        if (readBuffer.Length < requestedBytes)
            readBuffer = new byte[requestedBytes];

        var bytesRead = reader.ReadInto(readBuffer.AsSpan(0, requestedBytes));

        if (bytesRead == 0 && IsEndOfStream)
            return AudioDecoderChunk.EndOfStream;

        return new AudioDecoderChunk(readBuffer, 0, bytesRead, IsEndOfStream);
    }

    public int Read(Span<byte> destination)
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoder));

        return reader.ReadInto(destination);
    }

    public TimeSpan GetTotalTime()
    {
        throw new NotImplementedException();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        readBuffer = [];
        reader.Dispose();
        GC.SuppressFinalize(this);
    }
}
