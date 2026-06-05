using FFmpeg.AutoGen;

namespace SidereFlow.Media.FFmpeg;

internal sealed unsafe class FFmpegSwrContext : IDisposable
{
    public readonly SwrContext* pointer;
    public readonly int outputChannels;
    public readonly int outputSampleRate;
    public readonly AVSampleFormat outputSampleFormat;
    private bool disposed;
    public bool Disposed => disposed;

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
            FfmpegError.ThrowIfError(
                ffmpeg.swr_alloc_set_opts2(
                    &createdPointer,
                    &outputChannelLayout,
                    outputSampleFormat,
                    outputSampleRate,
                    &sourceCodecContext.pointer->ch_layout,
                    sourceCodecContext.pointer->sample_fmt,
                    sourceCodecContext.pointer->sample_rate,
                    0,
                    null),
                "create resample context");

            if (createdPointer == null)
                throw new Exception("Unable to allocate FFmpeg resample context.");

            FfmpegError.ThrowIfError(
                ffmpeg.swr_init(createdPointer),
                "initialize resample context");

            pointer = createdPointer;
            this.outputChannels = outputChannels;
            this.outputSampleRate = outputSampleRate;
            this.outputSampleFormat = outputSampleFormat;
        }
        finally
        {
            ffmpeg.av_channel_layout_uninit(&outputChannelLayout);
        }
    }

    public byte[] Convert(FFmpegFrame frame)
    {
        var outputSamples = ffmpeg.swr_get_out_samples(pointer, frame.SampleCount);
        if (outputSamples <= 0)
            return Array.Empty<byte>();

        using var buffer = new FFmpegAudioBuffer(
            outputChannels,
            outputSamples,
            outputSampleFormat);

        var convertedSamples = ffmpeg.swr_convert(
            pointer,
            buffer.pointer,
            buffer.capacitySamples,
            frame.pointer->extended_data,
            frame.SampleCount);
        FfmpegError.ThrowIfError(convertedSamples, "resample decoded audio frame");

        return buffer.CopyToManaged(convertedSamples);
    }

    public byte[] Drain()
    {
        var outputSamples = ffmpeg.swr_get_out_samples(pointer, 0);
        if (outputSamples <= 0)
            return Array.Empty<byte>();

        using var buffer = new FFmpegAudioBuffer(
            outputChannels,
            outputSamples,
            outputSampleFormat);

        var convertedSamples = ffmpeg.swr_convert(
            pointer,
            buffer.pointer,
            buffer.capacitySamples,
            null,
            0);
        FfmpegError.ThrowIfError(convertedSamples, "drain resample buffer");

        return buffer.CopyToManaged(convertedSamples);
    }

    public void Reset()
    {
        ffmpeg.swr_close(pointer);
        FfmpegError.ThrowIfError(
            ffmpeg.swr_init(pointer),
            "reinitialize resample context");
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        var ptr = pointer;
        ffmpeg.swr_free(&ptr);
    }
}
