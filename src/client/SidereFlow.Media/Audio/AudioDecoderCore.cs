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
    public TimeSpan TotalTime => context.TotalTime;
    public bool IsEndOfStream => decodeState.EndOfStream && outBuffer.IsEmpty;

    private bool disposed;
    public bool Disposed => disposed;

    public int ReadInto(Span<byte> destination)
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderCore));

        if (destination.Length == 0)
            return 0;

        if (destination.Length % OutputFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Destination length must align with block size {OutputFormat.BlockAlign}.");

        var copied = 0;
        while (copied < destination.Length)
        {
            copied += outBuffer.CopyTo(destination[copied..]);
            if (copied >= destination.Length)
                break;
            if (!pump.TryDecodeNextChunk())
                break;
        }
        return copied;
    }

    public TimeSpan Seek(TimeSpan position)
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderCore));

        outBuffer.Clear();
        context.Packet.Unref();
        context.Frame.Unref();

        var normalized = context.Seek(position);

        context.CodecContext.FlushBuffers();
        context.ResampleContext.Reset();
        decodeState.Reset();

        return normalized;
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
