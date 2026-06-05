using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal sealed unsafe class AudioDecoderPump
{
    private readonly AudioDecoderPipeline pipeline;
    private readonly AudioDecoderPendingBuffer pendingBuffer;
    private readonly AudioDecoderDecodeState decodeState;

    public AudioDecoderPump(
        AudioDecoderPipeline pipeline,
        AudioDecoderPendingBuffer pendingBuffer,
        AudioDecoderDecodeState decodeState)
    {
        this.pipeline = pipeline;
        this.pendingBuffer = pendingBuffer;
        this.decodeState = decodeState;
    }

    public bool TryDecodeNextChunk()
    {
        while (true)
        {
            var receiveResult = pipeline.CodecContext.ReceiveFrame(pipeline.Frame);

            if (receiveResult >= 0)
            {
                try
                {
                    pendingBuffer.Replace(pipeline.ResampleContext.Convert(pipeline.Frame));
                }
                finally
                {
                    pipeline.Frame.Unref();
                }

                if (!pendingBuffer.IsEmpty)
                    return true;

                continue;
            }

            if (FfmpegError.IsEndOfFile(receiveResult))
            {
                pendingBuffer.Replace(pipeline.ResampleContext.Drain());
                if (!pendingBuffer.IsEmpty)
                    return true;

                decodeState.EndOfStream = true;
                return false;
            }

            if (!FfmpegError.IsAgain(receiveResult))
                FfmpegError.ThrowIfError(receiveResult, "receive decoded audio frame");

            if (!decodeState.InputExhausted)
            {
                if (TryReadAndSendPacket())
                    continue;

                decodeState.InputExhausted = true;
            }

            if (!decodeState.FlushPacketSent)
            {
                FfmpegError.ThrowIfError(
                    pipeline.CodecContext.SendPacket(null),
                    "flush audio decoder");
                decodeState.FlushPacketSent = true;
                continue;
            }

            pendingBuffer.Replace(pipeline.ResampleContext.Drain());
            if (!pendingBuffer.IsEmpty)
                return true;

            decodeState.EndOfStream = true;
            return false;
        }
    }

    private bool TryReadAndSendPacket()
    {
        while (true)
        {
            var readResult = pipeline.FormatContext.ReadFrame(pipeline.Packet);
            if (readResult < 0)
            {
                if (FfmpegError.IsEndOfFile(readResult))
                {
                    pipeline.Packet.Unref();
                    return false;
                }

                FfmpegError.ThrowIfError(readResult, "read next audio packet");
            }

            try
            {
                if (pipeline.Packet.pointer->stream_index != pipeline.AudioStreamIndex)
                    continue;

                var sendResult = pipeline.CodecContext.SendPacket(pipeline.Packet);
                if (FfmpegError.IsAgain(sendResult))
                    return true;

                FfmpegError.ThrowIfError(sendResult, "submit audio packet to decoder");
                return true;
            }
            finally
            {
                pipeline.Packet.Unref();
            }
        }
    }
}
