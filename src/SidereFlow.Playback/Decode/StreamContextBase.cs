using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

internal unsafe class StreamContextBase
{
    public readonly AVFormatContext* formatContext;
    public readonly AVCodec* codec;
    public readonly int streamIndex;
    public readonly AVStream* stream;

    public StreamContextBase(
        AVFormatContext* formatContext,
        AVCodec* codec,
        int streamIndex)
    {
        this.formatContext = formatContext;
        this.codec = codec;
        this.streamIndex = streamIndex;
        stream = formatContext->streams[streamIndex];
    }

    public double GetTimebaseSec()
    {
        return ffmpeg.av_q2d(stream->time_base);
    }

    private static readonly AVRational TimeSpanTimeBase = new()
    {
        num = 1,
        den = (int)TimeSpan.TicksPerSecond,
    };

    public long GetSteamTimestamp(TimeSpan time)
    {
        return ffmpeg.av_rescale_q(
            time.Ticks,
            TimeSpanTimeBase,
            stream->time_base);
    }

    public int ReadFrame(FFmpegPacket packet)
    {
        return ffmpeg.av_read_frame(formatContext, packet.ptr);
    }

    public void SeekFrame(long timestamp, int flags)
    {
        FFmpegError.ThrowIfError(
            ffmpeg.av_seek_frame(formatContext, streamIndex, timestamp, flags),
            $"seek audio stream {streamIndex} to timestamp {timestamp}");
    }

    public TimeSpan GetDuration()
    {
        if (stream->duration == ffmpeg.AV_NOPTS_VALUE)
            return TimeSpan.Zero;
        var seconds = stream->duration * ffmpeg.av_q2d(stream->time_base);
        return TimeSpan.FromSeconds(seconds);
    }

    public TimeSpan GetCurrentTime(long pts)
    {
        if (pts == ffmpeg.AV_NOPTS_VALUE)
            return TimeSpan.Zero;
        var seconds = pts * ffmpeg.av_q2d(stream->time_base);
        return TimeSpan.FromSeconds(seconds);
    }
}
