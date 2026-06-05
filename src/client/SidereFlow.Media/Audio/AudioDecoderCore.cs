using FFmpeg.AutoGen;

namespace SidereFlow.Media.Audio;

internal class AudioDecoderCore : IDisposable
{
    private readonly AudioDecoderContext context;
    private readonly AudioDecoderOutBuffer outBuffer = new();
    private readonly DecodeState decodeState = new();
    private readonly AudioDecoderPump pump;

    public AudioDecoderCore(
        string filepath,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat)
    {
        context = new AudioDecoderContext(
            filepath,
            outputSampleRate,
            outputChannels,
            outputSampleFormat);
        pump = new AudioDecoderPump(context, outBuffer, decodeState);
    }

    public AudioDecoderOutputFormat OutputFormat => context.OutputFormat;
    public bool IsEndOfStream => decodeState.EndOfStream && outBuffer.IsEmpty;

    private bool disposed;
    public bool Disposed => disposed;

    public int ReadInto(Span<byte> dest)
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

    public TimeSpan GetFormatTimeTotal()
    {
        var streamIndex = context.AudioStreamIndex;
        return context.FormatContext.GetStreamDuration(streamIndex);
    }

    public TimeSpan GetFormatTimeCurrent()
    {
        var streamIndex = context.AudioStreamIndex;
        var pts = context.LastAvailablePacketPts;
        return context.FormatContext.GetCurrentTime(streamIndex, pts);
    }

    public void Seek(TimeSpan time)
    {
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
