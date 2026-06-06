using FFmpeg.AutoGen;

namespace SidereFlow.Media.FFmpeg;

internal sealed unsafe class FFmpegFormatContext : IDisposable
{
    public readonly AVFormatContext* pointer;
    private bool disposed;
    public bool Disposed => disposed;

    private static readonly AVRational TimeSpanTimeBase = new()
    {
        num = 1,
        den = (int)TimeSpan.TicksPerSecond,
    };

    public FFmpegFormatContext(string filepath)
    {
        AVFormatContext* createdPointer = null;
        try
        {
            FFmpegError.ThrowIfError(
                ffmpeg.avformat_open_input(&createdPointer, filepath, null, null),
                $"open audio source '{filepath}'");

            FFmpegError.ThrowIfError(
                ffmpeg.avformat_find_stream_info(createdPointer, null),
                $"read stream info for '{filepath}'");
            pointer = createdPointer;
        }
        catch
        {
            if (createdPointer != null)
                ffmpeg.avformat_close_input(&createdPointer);
            throw;
        }
    }

    public int FindBestAudioStream(out AVCodec* codec)
    {
        AVCodec* codecPointer = null;
        var streamIndex = ffmpeg.av_find_best_stream(
            pointer,
            AVMediaType.AVMEDIA_TYPE_AUDIO,
            -1,
            -1,
            &codecPointer,
            0);
        codec = codecPointer;
        return streamIndex;
    }

    public AVStream* GetStream(int streamIndex)
    {
        return pointer->streams[streamIndex];
    }

    public double CalculateTimebaseSec(int streamIndex)
    {
        var stream = pointer->streams[streamIndex];
        return ffmpeg.av_q2d(stream->time_base);
    }

    public long ToSteamTimestamp(int streamIndex, TimeSpan time)
    {
        var stream = pointer->streams[streamIndex];
        return ffmpeg.av_rescale_q(
            time.Ticks,
            TimeSpanTimeBase,
            stream->time_base);
    }

    public int ReadFrame(FFmpegPacket packet)
    {
        return ffmpeg.av_read_frame(pointer, packet.pointer);
    }

    public void SeekFrame(int streamIndex, long timestamp, int flags)
    {
        FFmpegError.ThrowIfError(
            ffmpeg.av_seek_frame(pointer, streamIndex, timestamp, flags),
            $"seek audio stream {streamIndex} to timestamp {timestamp}");
    }

    public TimeSpan GetStreamDuration(int streamIndex)
    {
        var stream = pointer->streams[streamIndex];
        if (stream->duration == ffmpeg.AV_NOPTS_VALUE)
            return TimeSpan.Zero;
        var seconds = stream->duration * ffmpeg.av_q2d(stream->time_base);
        return TimeSpan.FromSeconds(seconds);
    }

    public TimeSpan GetCurrentTime(int streamIndex, long pts)
    {
        if (pts == ffmpeg.AV_NOPTS_VALUE)
            return TimeSpan.Zero;
        var stream = pointer->streams[streamIndex];
        var seconds = pts * ffmpeg.av_q2d(stream->time_base);
        return TimeSpan.FromSeconds(seconds);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        var ptr = pointer;
        ffmpeg.avformat_close_input(&ptr);
    }
}
