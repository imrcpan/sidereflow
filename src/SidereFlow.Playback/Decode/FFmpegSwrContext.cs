using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

internal unsafe class FFmpegSwrContext : IDisposable
{
    public readonly SwrContext* ptr;
    private readonly int outputChannels;
    private readonly AVSampleFormat outputSampleFormat;

    public FFmpegSwrContext(
        FFmpegCodecContext sourceCodecContext,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat)
    {
        AVChannelLayout outputChannelLayout = default;
        ffmpeg.av_channel_layout_default(&outputChannelLayout, outputChannels);

        try
        {
            SwrContext* createdPointer = null;
            FFmpegError.ThrowIfError(
                ffmpeg.swr_alloc_set_opts2(
                    &createdPointer,
                    &outputChannelLayout,
                    outputSampleFormat,
                    outputSampleRate,
                    &sourceCodecContext.ptr->ch_layout,
                    sourceCodecContext.ptr->sample_fmt,
                    sourceCodecContext.ptr->sample_rate,
                    0,
                    null),
                "create resample context");

            if (createdPointer == null)
                throw new Exception("Unable to allocate FFmpeg resample context.");

            FFmpegError.ThrowIfError(
                ffmpeg.swr_init(createdPointer),
                "initialize resample context");

            ptr = createdPointer;
            this.outputChannels = outputChannels;
            this.outputSampleFormat = outputSampleFormat;
        }
        finally
        {
            ffmpeg.av_channel_layout_uninit(&outputChannelLayout);
        }
    }

    public byte[] Convert(FFmpegFrame? frame)
    {
        var outputSamples = ffmpeg.swr_get_out_samples(
            ptr, frame == null ? 0 : frame.ptr->nb_samples);
        if (outputSamples <= 0)
            return [];

        using var result = new FFmpegAudioResult(
            outputChannels,
            outputSamples,
            outputSampleFormat);

        var convertedSamples = ffmpeg.swr_convert(
            ptr,
            result.ptr,
            result.capacitySamples,
            frame == null ? null : frame.ptr->extended_data,
            frame == null ? 0 : frame.ptr->nb_samples);
        FFmpegError.ThrowIfError(convertedSamples,
            frame == null ? "drain resample buffer" : "resample decoded audio frame");

        return result.CopyToManaged(convertedSamples);
    }

    public byte[] Drain() => Convert(null);

    public void Reset()
    {
        ffmpeg.swr_close(ptr);
        FFmpegError.ThrowIfError(
            ffmpeg.swr_init(ptr),
            "reinitialize resample context");
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;

        var _ptr = ptr;
        ffmpeg.swr_free(&_ptr);

        GC.SuppressFinalize(this);
    }
}
