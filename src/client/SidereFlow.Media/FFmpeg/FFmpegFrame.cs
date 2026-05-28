using FFmpeg.AutoGen;

namespace SidereFlow.Media.FFmpeg;

internal sealed unsafe class FFmpegFrame : IDisposable
{
    public readonly AVFrame* pointer;
    private bool disposed;
    public bool Disposed => disposed;

    public FFmpegFrame()
    {
        pointer = ffmpeg.av_frame_alloc();
        if (pointer == null)
            throw new Exception("Unable to allocate FFmpeg frame.");
    }

    public void Unref()
    {
        ffmpeg.av_frame_unref(pointer);
    }

    public int SampleCount => pointer->nb_samples;
    public AVSampleFormat SampleFormat => (AVSampleFormat)pointer->format;
    public int SampleRate => pointer->sample_rate;
    public AVChannelLayout ChannelLayout => pointer->ch_layout;

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        var ptr = pointer;
        ffmpeg.av_frame_free(&ptr);
    }
}