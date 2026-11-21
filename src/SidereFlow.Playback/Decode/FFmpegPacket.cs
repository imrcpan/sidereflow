using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

internal unsafe class FFmpegPacket : IDisposable
{
    public readonly AVPacket* ptr;

    public int streamIndex => ptr->stream_index;
    public long pts => ptr->pts;

    public FFmpegPacket()
    {
        ptr = ffmpeg.av_packet_alloc();
        if (ptr == null)
            throw new Exception("Unable to allocate FFmpeg packet.");
    }

    public void Unref()
    {
        ffmpeg.av_packet_unref(ptr);
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;
     
        var _ptr = ptr;
        ffmpeg.av_packet_free(&_ptr);
        
        GC.SuppressFinalize(this);
    }
}
