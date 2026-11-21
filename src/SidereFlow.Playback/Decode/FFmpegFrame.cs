using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

public unsafe struct FFmpegRgb888x(AVFrame* ptr)
{
    public readonly AVFrame* ptr = ptr;
}

public unsafe class FFmpegFrame : IDisposable
{
    public readonly AVFrame* ptr;

    public FFmpegFrame()
    {
        ptr = ffmpeg.av_frame_alloc();
        if (ptr == null)
            throw new Exception("Unable to allocate FFmpeg frame.");
    }

    public void Unref()
    {
        ffmpeg.av_frame_unref(ptr);
    }

    public TimeSpan GetFrameTime(double timebaseSec)
    {
        var pts = ptr->pts;

        if (pts == ffmpeg.AV_NOPTS_VALUE)
            pts = ptr->pkt_dts;

        if (pts == ffmpeg.AV_NOPTS_VALUE)
            pts = ptr->best_effort_timestamp;

        if (pts == ffmpeg.AV_NOPTS_VALUE)
            return TimeSpan.Zero;

        var seconds = pts * timebaseSec;
        return TimeSpan.FromSeconds(seconds);
    }

    private AVFrame* ptrRgb888x = null;
    private SwsContext* swsContext = null;

    private void PtrRgb888xFree()
    {
        if (ptrRgb888x == null)
            return;
        var _ptrRgb888x = ptrRgb888x;
        ffmpeg.av_frame_free(&_ptrRgb888x);
        ptrRgb888x = null;
    }

    public FFmpegRgb888x? GetVideoRgb888x()
    {
        if (ptrRgb888x == null ||
            ptrRgb888x->width != ptr->width ||
            ptrRgb888x->height != ptr->height)
        {
            PtrRgb888xFree();

            ptrRgb888x = ffmpeg.av_frame_alloc();
            if (ptrRgb888x == null)
                throw new Exception("Unable to allocate FFmpeg frame.");

            ptrRgb888x->format = (int)AVPixelFormat.AV_PIX_FMT_RGB0;
            ptrRgb888x->width = ptr->width;
            ptrRgb888x->height = ptr->height;

            var error = ffmpeg.av_frame_get_buffer(ptrRgb888x, 32);
            if (error < 0)
                PtrRgb888xFree();
            FFmpegError.ThrowIfError(error, "av_frame_get_buffer");
        }

        swsContext = ffmpeg.sws_getCachedContext(
            swsContext,
            ptr->width,
            ptr->height,
            (AVPixelFormat)ptr->format,
            ptr->width,
            ptr->height,
            AVPixelFormat.AV_PIX_FMT_RGB0,
            (int)SwsFlags.SWS_FAST_BILINEAR,
            null,
            null,
            null);
        if (swsContext == null)
            throw new InvalidOperationException("Failed to create SwsContext.");

        FFmpegError.ThrowIfError(ffmpeg.sws_scale(
                swsContext,
                ptr->data,
                ptr->linesize,
                0,
                ptr->height,
                ptrRgb888x->data,
                ptrRgb888x->linesize),
            "sws_scale when FFmpegFrame AsVideoRgb888x");

        return new FFmpegRgb888x(ptrRgb888x);
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;

        var _ptr = ptr;
        ffmpeg.av_frame_free(&_ptr);

        PtrRgb888xFree();

        if (swsContext != null)
        {
            ffmpeg.sws_freeContext(swsContext);
            swsContext = null;
        }

        GC.SuppressFinalize(this);
    }
}
