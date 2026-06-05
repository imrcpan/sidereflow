using FFmpeg.AutoGen;

namespace SidereFlow.Media.FFmpeg;

internal sealed unsafe class FFmpegPacket : IDisposable
{
    public readonly AVPacket* pointer;

    public int PacketStreamIndex => pointer->stream_index;
    public long Pts => pointer->pts;
    
    private bool disposed;
    public bool Disposed => disposed;
    
    public FFmpegPacket()
    {
        pointer = ffmpeg.av_packet_alloc();
        if (pointer == null)
            throw new Exception("Unable to allocate FFmpeg packet.");
    }

    public void Unref()
    {
        ffmpeg.av_packet_unref(pointer);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        var ptr = pointer;
        ffmpeg.av_packet_free(&ptr);
    }
}
