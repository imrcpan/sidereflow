using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Tests.FFmpeg;

internal sealed unsafe class OpenedAudioDecoder : IDisposable
{
    public readonly FFmpegFormatContext FormatContext;
    public readonly FFmpegCodecContext CodecContext;
    public readonly FFmpegPacket Packet;
    public readonly FFmpegFrame Frame;
    public readonly int StreamIndex;

    public OpenedAudioDecoder(string filepath)
    {
        FormatContext = new FFmpegFormatContext(filepath);

        StreamIndex = FormatContext.FindBestAudioStream(out var codec);
        FFmpegError.ThrowIfError(StreamIndex, $"find audio stream for '{filepath}'");
        if (codec == null)
            throw new InvalidOperationException($"No decoder found for '{filepath}'.");

        var stream = FormatContext.GetStream(StreamIndex);
        CodecContext = new FFmpegCodecContext(codec);
        CodecContext.ApplyCodecParameters(stream->codecpar);
        CodecContext.EnsureAudioChannelLayout(stream->codecpar);
        CodecContext.Open(codec);

        Packet = new FFmpegPacket();
        Frame = new FFmpegFrame();
    }

    public bool TryReadNextFrame()
    {
        while (true)
        {
            var readResult = FormatContext.ReadFrame(Packet);
            if (readResult < 0)
            {
                if (FFmpegError.IsEndOfFile(readResult))
                    return false;

                FFmpegError.ThrowIfError(readResult, "read next audio packet");
            }

            try
            {
                if (Packet.pointer->stream_index != StreamIndex)
                    continue;

                FFmpegError.ThrowIfError(
                    CodecContext.SendPacket(Packet),
                    "submit audio packet to decoder");

                while (true)
                {
                    var receiveResult = CodecContext.ReceiveFrame(Frame);
                    if (receiveResult >= 0)
                        return true;
                    if (FFmpegError.IsEAGAIN(receiveResult))
                        break;
                    FFmpegError.ThrowIfError(receiveResult, "receive decoded audio frame");
                }
            }
            finally
            {
                Packet.Unref();
            }
        }
    }

    public void Dispose()
    {
        Frame.Dispose();
        Packet.Dispose();
        CodecContext.Dispose();
        FormatContext.Dispose();
    }
}
