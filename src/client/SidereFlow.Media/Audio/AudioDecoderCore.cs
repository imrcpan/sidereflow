using FFmpeg.AutoGen;
using SidereFlow.Infra.Logging;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal class AudioDecoderCore : IDisposable
{
    private readonly AudioDecoderContext context;
    private readonly AudioDecoderOutBuffer outBuffer = new();
    private readonly DecodeState decodeState = new();
    private readonly AudioDecoderPump pump;

    public AudioDecoderCore(
        string filepath,
        Logger logger,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat)
    {
        if (FFmpegError.Logger == null)
            FFmpegError.Logger = logger;
        context = new AudioDecoderContext(
            filepath,
            outputSampleRate,
            outputChannels,
            outputSampleFormat);
        pump = new AudioDecoderPump(context, outBuffer, decodeState);
    }

    public FFmpegOutputFormat OutputFormat => context.OutputFormat;
    public bool IsEndOfStream => decodeState.EndOfStream && outBuffer.IsEmpty;

    private bool disposed;
    public bool Disposed => disposed;

    // This function must not be called concurrently with seek.
    // These two functions are not thread-safe with respect to each other.
    public int Read(Span<byte> dest)
    {
        if (dest.Length == 0)
            return 0;

        if (dest.Length % OutputFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Destination length must align with block size {OutputFormat.BlockAlign}.");

        var copied = 0;
        while (copied < dest.Length)
        {
            copied += outBuffer.CopyTo(dest[copied..]);
            if (copied >= dest.Length)
                break;
            if (!pump.TryDecodeNextChunk())
                break;
        }
        return copied;
    }

    public TimeSpan GetTotalTime()
    {
        var streamIndex = context.AudioStreamIndex;
        return context.FormatContext.GetStreamDuration(streamIndex);
    }

    public TimeSpan GetPacketTime()
    {
        var streamIndex = context.AudioStreamIndex;
        var pts = context.LastAvailablePacketPts;
        return context.FormatContext.GetCurrentTime(streamIndex, pts);
    }

    public TimeSpan GetFrameTime()
    {
        return context.LastAvailableFrameTime;
    }

    public TimeSpan GetFrameNoZeroTime()
    {
        return context.LastAvailableNoZeroFrameTime;
    }

    public void Seek(TimeSpan time)
    {
        outBuffer.Clear();
        context.Packet.Unref();
        pump.Clear();
        context.Frame.Unref();

        var streamIndex = context.AudioStreamIndex;
        var timestamp = context.FormatContext
            .ToSteamTimestamp(streamIndex, time);

        context.FormatContext.SeekFrame(
            streamIndex, timestamp,
            ffmpeg.AVSEEK_FLAG_BACKWARD | ffmpeg.AVSEEK_FLAG_ANY
        );

        context.CodecContext.FlushBuffers();
        context.ResampleContext.Reset();
        decodeState.Reset();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        outBuffer.Clear();
        context.Dispose();
        GC.SuppressFinalize(this);
    }
}
