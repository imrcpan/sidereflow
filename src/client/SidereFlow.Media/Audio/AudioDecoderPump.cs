using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal class AudioDecoderPump(
    AudioDecoderContext context,
    AudioDecoderOutBuffer outBuffer,
    DecodeState decodeState)
{
    // Produce the next segment of PCM data deliverable to the upper layer as much as possible.
    // Return false only if stream is completely end.
    // AudioDecoderOutBuffer will be overwritten.
    public bool TryDecodeNextChunk()
    {
        while (true)
        {
            var receiveResult = context.CodecContext.ReceiveFrame(context.Frame);

            // Case 1: Success receive one frame.
            if (receiveResult >= 0)
            {
                try
                {
                    var streamIndex = context.AudioStreamIndex;
                    var timebaseSec = context.FormatContext.CalculateTimebaseSec(streamIndex);
                    var codecFrameTime = context.Frame.GetFrameTime(timebaseSec);
                    
                    context.LastAvailableFrameTime = codecFrameTime;
                    if (codecFrameTime != TimeSpan.Zero)
                        context.LastAvailableNoZeroFrameTime = codecFrameTime;
                    
                    var resample = context.ResampleContext.Convert(context.Frame);
                    outBuffer.ReplaceWithNew(resample);
                }
                finally
                {
                    context.Frame.Unref();
                }
                if (!outBuffer.IsEmpty)
                    return true;
                continue;
            }

            // Case 2: Decoder report EOF.
            // Resampler internally may have pending delayed samples.
            if (FFmpegError.IsEndOfFile(receiveResult))
            {
                var resample = context.ResampleContext.Drain();
                outBuffer.ReplaceWithNew(resample);
                if (!outBuffer.IsEmpty)
                    return true;
                decodeState.EndOfStream = true;
                return false;
            }

            // Case 3: Unrecoverable error.
            if (!FFmpegError.IsAgain(receiveResult))
                FFmpegError.ThrowIfError(receiveResult, "receive decoded audio frame");

            // Case 4: Receive EAGAIN.
            // Means decoder need more packet input.
            if (!decodeState.InputExhausted)
            {
                if (TryReadAndSendPacket())
                    continue;
                decodeState.InputExhausted = true;
            }

            if (!decodeState.FlushPacketSent)
            {
                FFmpegError.ThrowIfError(
                    context.CodecContext.SendPacket(null),
                    "flush audio decoder");
                decodeState.FlushPacketSent = true;
                continue;
            }

            // Recheck pending delayed samples in resampler.
            outBuffer.ReplaceWithNew(context.ResampleContext.Drain());
            if (!outBuffer.IsEmpty)
                return true;

            decodeState.EndOfStream = true;
            return false;
        }
    }

    // Read packet and fill encoder.
    // Return false only if audio source is in EOF.
    private bool TryReadAndSendPacket()
    {
        while (true)
        {
            var readResult = context.FormatContext.ReadFrame(context.Packet);
            if (readResult < 0)
            {
                if (FFmpegError.IsEndOfFile(readResult))
                {
                    context.Packet.Unref();
                    return false;
                }
                FFmpegError.ThrowIfError(readResult, "read next audio packet");
            }
            try
            {
                if (context.Packet.PacketStreamIndex != context.AudioStreamIndex)
                    continue;
                context.LastAvailablePacketPts = context.Packet.Pts;

                var sendResult = context.CodecContext.SendPacket(context.Packet);

                // Input queue of encoder is full.
                if (FFmpegError.IsAgain(sendResult))
                    return true;

                FFmpegError.ThrowIfError(sendResult, "submit audio packet to decoder");

                return true;
            }
            finally
            {
                context.Packet.Unref();
            }
        }
    }
}
