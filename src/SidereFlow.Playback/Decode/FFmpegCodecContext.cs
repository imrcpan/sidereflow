using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

internal unsafe class FFmpegCodecContext : IDisposable
{
    public static FFmpegCodecContext CreateAudioContext(MediaContext mediaContext)
    {
        if (mediaContext.AudioStream == null)
            throw new InvalidOperationException($"No decoder found for file <{mediaContext.MediaFilepath}>.");
        var audioContext = new FFmpegCodecContext(mediaContext.AudioStream.codec);
        audioContext.ApplyCodecParameters(mediaContext.AudioStream.stream->codecpar);
        audioContext.EnsureAudioChannelLayout(mediaContext.AudioStream.stream->codecpar);
        audioContext.Open(mediaContext.AudioStream.codec);
        return audioContext;
    }

    public static FFmpegCodecContext CreateVideoContext(MediaContext mediaContext)
    {
        if (mediaContext.VideoStream == null)
            throw new InvalidOperationException($"No decoder found for file <{mediaContext.MediaFilepath}>.");
        var videoContext = new FFmpegCodecContext(mediaContext.VideoStream.codec);
        videoContext.ApplyCodecParameters(mediaContext.VideoStream.stream->codecpar);
        FFmpegHardwareDecode.TryEnable(videoContext);
        videoContext.Open(mediaContext.VideoStream.codec);
        FFmpegError.Logger.Info($"VideoDecoder using device {videoContext.GetCurrentDevice()}.");
        return videoContext;
    }

    public readonly AVCodecContext* ptr;

    private FFmpegCodecContext(AVCodec* codec)
    {
        ptr = ffmpeg.avcodec_alloc_context3(codec);
        if (ptr == null)
            throw new Exception("Unable to allocate FFmpeg codec context.");
    }

    private void ApplyCodecParameters(AVCodecParameters* codecParameters)
    {
        FFmpegError.ThrowIfError(
            ffmpeg.avcodec_parameters_to_context(ptr, codecParameters),
            "copy codec parameters into decoder context");
    }

    private void EnsureAudioChannelLayout(AVCodecParameters* codecParameters)
    {
        if (ffmpeg.av_channel_layout_check(&ptr->ch_layout) != 0)
            return;

        var channels = ptr->ch_layout.nb_channels;
        if (channels <= 0)
            channels = codecParameters->ch_layout.nb_channels;
        if (channels <= 0)
            throw new Exception("Unable to determine source audio channel layout.");

        ffmpeg.av_channel_layout_default(&ptr->ch_layout, channels);
    }

    private void Open(AVCodec* codec)
    {
        FFmpegError.ThrowIfError(
            ffmpeg.avcodec_open2(ptr, codec, null),
            "open audio decoder");
    }

    public int SendPacket(FFmpegPacket? packet)
    {
        var packetPointer = packet is null
            ? null
            : packet.ptr;
        return ffmpeg.avcodec_send_packet(ptr, packetPointer);
    }

    public int ReceiveFrame(FFmpegFrame frame)
    {
        return ffmpeg.avcodec_receive_frame(ptr, frame.ptr);
    }

    public void FlushBuffers()
    {
        ffmpeg.avcodec_flush_buffers(ptr);
    }

    public string GetCurrentDevice()
    {
        if (ptr->hw_device_ctx != null)
        {
            var hw = (AVHWDeviceContext*)ptr->hw_device_ctx->data;
            var device = ffmpeg.av_hwdevice_get_type_name(hw->type);
            return string.IsNullOrWhiteSpace(device) ? "unknown" : device;
        }
        return "cpu";
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;

        var _ptr = ptr;
        ffmpeg.avcodec_free_context(&_ptr);

        GC.SuppressFinalize(this);
    }
}
