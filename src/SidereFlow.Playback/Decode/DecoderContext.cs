namespace SidereFlow.Playback.Decode;

internal class DecoderContext(
    FFmpegCodecContext codecContext,
    StreamContextBase streamContext) : IDisposable
{
    public readonly FFmpegCodecContext CodecContext = codecContext;
    public readonly StreamContextBase StreamContext = streamContext;
    public readonly FFmpegFrame Frame = new();
    public readonly FFmpegPacket Packet = new();

    public long LastAvailablePacketPts = 0;
    public TimeSpan LastAvailableFrameTime = TimeSpan.Zero;
    public TimeSpan LastAvailableNoZeroFrameTime = TimeSpan.Zero;

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;

        Frame.Dispose();
        Packet.Dispose();

        GC.SuppressFinalize(this);
    }
}
