namespace SidereFlow.Media.Audio;

internal sealed class AudioDecoderCore : IDisposable
{
    private readonly AudioDecoderPipeline pipeline;
    private readonly AudioDecoderPendingBuffer pendingBuffer = new();
    private readonly AudioDecoderDecodeState decodeState = new();
    private readonly AudioDecoderPump pump;

    private bool disposed;

    public AudioDecoderCore(
        string filepath,
        int outputSampleRate,
        int outputChannels,
        FFmpeg.AutoGen.AVSampleFormat outputSampleFormat)
    {
        pipeline = new AudioDecoderPipeline(
            filepath,
            outputSampleRate,
            outputChannels,
            outputSampleFormat);
        pump = new AudioDecoderPump(pipeline, pendingBuffer, decodeState);
    }

    public AudioDecoderOutputFormat OutputFormat => pipeline.OutputFormat;

    public bool IsEndOfStream => decodeState.EndOfStream && pendingBuffer.IsEmpty;

    public int ReadInto(Span<byte> destination)
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderCore));

        if (destination.Length == 0)
            return 0;

        if (destination.Length % OutputFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Destination length must align with block size {OutputFormat.BlockAlign}.",
                nameof(destination));

        var totalWritten = 0;

        while (totalWritten < destination.Length)
        {
            totalWritten += pendingBuffer.CopyTo(destination[totalWritten..]);
            if (totalWritten >= destination.Length)
                break;

            if (!pump.TryDecodeNextChunk())
                break;
        }

        return totalWritten;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;

        pendingBuffer.Clear();
        pipeline.Dispose();
        GC.SuppressFinalize(this);
    }
}
