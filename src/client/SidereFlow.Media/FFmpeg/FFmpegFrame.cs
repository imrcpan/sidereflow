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

    public TimeSpan GetFrameTime(AVStream* stream)
    {
        var pts = pointer->pts;
    
        if (pts == ffmpeg.AV_NOPTS_VALUE)
            pts = pointer->pkt_dts;
    
        if (pts == ffmpeg.AV_NOPTS_VALUE)
            pts = pointer->best_effort_timestamp;
    
        if (pts == ffmpeg.AV_NOPTS_VALUE)
            return TimeSpan.Zero;
    
        var seconds = pts * ffmpeg.av_q2d(stream->time_base);
        return TimeSpan.FromSeconds(seconds);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        var ptr = pointer;
        ffmpeg.av_frame_free(&ptr);
    }
}