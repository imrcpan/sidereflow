using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal sealed unsafe class AudioDecoderPump(
    AudioDecoderContext context,
    AudioDecoderOutBuffer outBuffer,
    DecodeState decodeState)
{
    // Produce the next segment of PCM data deliverable to the upper layer as much as possible.
    // Return false only if stream is completely end.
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
            if (FfmpegError.IsEndOfFile(receiveResult))
            {
                var resample = context.ResampleContext.Drain();
                outBuffer.ReplaceWithNew(resample);
                if (!outBuffer.IsEmpty)
                    return true;
                decodeState.EndOfStream = true;
                return false;
            }

            // Case 3: Unrecoverable error.
            if (!FfmpegError.IsAgain(receiveResult))
                FfmpegError.ThrowIfError(receiveResult, "receive decoded audio frame");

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
                FfmpegError.ThrowIfError(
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
                if (FfmpegError.IsEndOfFile(readResult))
                {
                    context.Packet.Unref();
                    return false;
                }
                FfmpegError.ThrowIfError(readResult, "read next audio packet");
            }
            try
            {
                if (context.Packet.pointer->stream_index != context.AudioStreamIndex)
                    continue;

                var sendResult = context.CodecContext.SendPacket(context.Packet);
                
                // Input queue of encoder is full.
                if (FfmpegError.IsAgain(sendResult))
                    return true;

                FfmpegError.ThrowIfError(sendResult, "submit audio packet to decoder");
                
                return true;
            }
            finally
            {
                context.Packet.Unref();
            }
        }
    }
}
