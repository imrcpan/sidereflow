using SidereFlow.Infra.Performance;

namespace SidereFlow.Playback.Decode;

internal readonly record struct DecoderOutput(
    FFmpegFrame Frame,
    bool EndOfStream);

internal readonly record struct DecoderPerf(
    PerfItem PerfReceiveFrame,
    PerfItem PerfReadFrame,
    PerfItem PerfSendPacket);

internal class Decoder(DecoderContext context, DecoderPerf? perf = null)
{
    public readonly DecoderState DecoderState = new();

    // Return false only if stream is completely end.
    public bool TryDecodeFrame()
    {
        while (true)
        {
            context.Frame.Unref();
            perf?.PerfReceiveFrame.Start();
            var receiveResult = context.CodecContext.ReceiveFrame(context.Frame);
            perf?.PerfReceiveFrame.End();

            // Case 1: Success receive one frame.
            if (receiveResult >= 0)
            {
                var timebaseSec = context.StreamContext.GetTimebaseSec();
                var codecFrameTime = context.Frame.GetFrameTime(timebaseSec);

                context.LastAvailableFrameTime = codecFrameTime;
                if (codecFrameTime != TimeSpan.Zero)
                    context.LastAvailableNoZeroFrameTime = codecFrameTime;

                return true;
            }

            // Case 2: Decoder report EOF.
            // Resampler internally may have pending delayed samples.
            if (FFmpegError.IsEndOfFile(receiveResult))
            {
                DecoderState.EndOfStream = true;
                return false;
            }

            // Case 3: Unrecoverable error.
            if (!FFmpegError.IsEAGAIN(receiveResult))
            {
                FFmpegError.Logger?.Error(
                    $"FFmpeg ReceiveFrame Failed: " +
                    $"ErrorCode={receiveResult}, " +
                    $"InputExhausted={DecoderState.InputExhausted}, " +
                    $"FlushPacketSent={DecoderState.FlushPacketSent}, " +
                    $"SendPacketPendingRetry={packetPendingRetry}, " +
                    $"LastPacketPts={context.LastAvailablePacketPts}, " +
                    $"LastFrameTime={context.LastAvailableFrameTime}.");
                FFmpegError.ThrowIfError(receiveResult, "receive decoded media frame");
            }

            // Case 4: Receive EAGAIN.
            // Means decoder need more packet input.
            if (DecoderState.FlushPacketSent)
                FFmpegError.ThrowIfError(receiveResult,
                    "unexpectedly received EAGAIN again after FlushPacketSent");

            if (!DecoderState.InputExhausted)
            {
                if (TryReadAndSendPacket())
                    continue;
                DecoderState.InputExhausted = true;
            }

            FFmpegError.ThrowIfError(
                context.CodecContext.SendPacket(null),
                "flush media decoder");
            DecoderState.FlushPacketSent = true;
        }
    }

    private bool packetPendingRetry = false;

    public void Clear()
    {
        packetPendingRetry = false;
    }

    // Read packet and fill encoder.
    // Return false only if media source is in EOF.
    private bool TryReadAndSendPacket()
    {
        while (true)
        {
            if (!packetPendingRetry)
            {
                perf?.PerfReadFrame.Start();
                var readResult = context.StreamContext.ReadFrame(context.Packet);
                perf?.PerfReadFrame.End();
                
                if (readResult < 0 && FFmpegError.IsEndOfFile(readResult))
                {
                    context.Packet.Unref();
                    return false;
                }
                FFmpegError.ThrowIfError(readResult, "read next media packet");

                if (context.Packet.streamIndex != context.StreamContext.streamIndex)
                {
                    context.Packet.Unref();
                    continue;
                }
                context.LastAvailablePacketPts = context.Packet.pts;
            }

            perf?.PerfSendPacket.Start();
            var sendResult = context.CodecContext.SendPacket(context.Packet);
            perf?.PerfSendPacket.End();

            // Input queue of encoder is full.
            if (FFmpegError.IsEAGAIN(sendResult))
            {
                packetPendingRetry = true;
                return true;
            }
            packetPendingRetry = false;

            context.Packet.Unref();

            FFmpegError.ThrowIfError(sendResult, "submit media packet to decoder");
            return true;
        }
    }
}
