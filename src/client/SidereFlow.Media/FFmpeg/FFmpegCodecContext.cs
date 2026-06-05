using FFmpeg.AutoGen;

namespace SidereFlow.Media.FFmpeg;

internal sealed unsafe class FFmpegCodecContext : IDisposable
{
    public readonly AVCodecContext* pointer;
    private bool disposed;
    public bool Disposed => disposed;

    public FFmpegCodecContext(AVCodec* codec)
    {
        pointer = ffmpeg.avcodec_alloc_context3(codec);
        if (pointer == null)
            throw new Exception("Unable to allocate FFmpeg codec context.");
    }

    public AVChannelLayout ChannelLayout => pointer->ch_layout;
    public AVSampleFormat SampleFormat => pointer->sample_fmt;
    public int SampleRate => pointer->sample_rate;

    public void ApplyCodecParameters(AVCodecParameters* codecParameters)
    {
        FFmpegError.ThrowIfError(
            ffmpeg.avcodec_parameters_to_context(pointer, codecParameters),
            "copy codec parameters into decoder context");
    }

    public void EnsureAudioChannelLayout(AVCodecParameters* codecParameters)
    {
        if (ffmpeg.av_channel_layout_check(&pointer->ch_layout) != 0)
            return;

        var channels = pointer->ch_layout.nb_channels;
        if (channels <= 0)
            channels = codecParameters->ch_layout.nb_channels;
        if (channels <= 0)
            throw new Exception("Unable to determine source audio channel layout.");

        ffmpeg.av_channel_layout_default(&pointer->ch_layout, channels);
    }

    public void Open(AVCodec* codec)
    {
        FFmpegError.ThrowIfError(
            ffmpeg.avcodec_open2(pointer, codec, null),
            "open audio decoder");
    }

    public int SendPacket(FFmpegPacket? packet)
    {
        var packetPointer = packet is null
            ? (AVPacket*)null
            : packet.pointer;
        return ffmpeg.avcodec_send_packet(pointer, packetPointer);
    }

    public int ReceiveFrame(FFmpegFrame frame)
    {
        return ffmpeg.avcodec_receive_frame(pointer, frame.pointer);
    }

    public void FlushBuffers()
    {
        ffmpeg.avcodec_flush_buffers(pointer);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        var ptr = pointer;
        ffmpeg.avcodec_free_context(&ptr);
    }
}
