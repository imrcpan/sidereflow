using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

internal unsafe class AudioStream : StreamContextBase
{
    public readonly PcmFormat Format;

    public AudioStream(
        AVFormatContext* formatContext,
        AVCodec* codec,
        int streamIndex)
        : base(formatContext, codec, streamIndex)
    {
        if (streamIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(streamIndex));
        Format = new PcmFormat(
            SampleRate: stream->codecpar->sample_rate,
            Channels: stream->codecpar->ch_layout.nb_channels,
            SampleFormat: PcmConvert.ToInterleavedPcmSampleFormat(
                (AVSampleFormat)stream->codecpar->format)
        );
    }
}

internal unsafe class VideoStream : StreamContextBase
{
    public readonly VideoFormat Format;

    public VideoStream(
        AVFormatContext* formatContext,
        AVCodec* codec,
        int streamIndex)
        : base(formatContext, codec, streamIndex)
    {
        if (streamIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(streamIndex));
        Format = new VideoFormat(
            Width: stream->codecpar->width,
            Height: stream->codecpar->height,
            FrameRate: new Rational(
                Num: stream->codecpar->framerate.num,
                Den: stream->codecpar->framerate.den));
    }
}

internal unsafe class MediaContext : IDisposable
{
    private readonly AVFormatContext* audioFormatContext;
    private readonly AVFormatContext* videoFormatContext;

    public readonly AudioStream? AudioStream;
    public readonly VideoStream? VideoStream;

    public readonly string MediaFilepath;

    public MediaContext(string filepath)
    {
        MediaFilepath = filepath;
        AVFormatContext* _audioFormatContext = null;
        AVFormatContext* _videoFormatContext = null;
        try
        {
            FFmpegError.ThrowIfError(
                ffmpeg.avformat_open_input(&_audioFormatContext, filepath, null, null),
                $"open media source '{filepath}'");
            FFmpegError.ThrowIfError(
                ffmpeg.avformat_find_stream_info(_audioFormatContext, null),
                $"read stream info for '{filepath}'");
            
            FFmpegError.ThrowIfError(
                ffmpeg.avformat_open_input(&_videoFormatContext, filepath, null, null),
                $"open media source '{filepath}'");
            FFmpegError.ThrowIfError(
                ffmpeg.avformat_find_stream_info(_videoFormatContext, null),
                $"read stream info for '{filepath}'");
            
            audioFormatContext = _audioFormatContext;
            videoFormatContext = _videoFormatContext;

            AVCodec* audioCodec = null;
            var audioStreamIndex = ffmpeg.av_find_best_stream(
                audioFormatContext,
                AVMediaType.AVMEDIA_TYPE_AUDIO,
                -1,
                -1,
                &audioCodec,
                0);
            AudioStream = audioStreamIndex < 0
                ? null
                : new AudioStream(audioFormatContext, audioCodec, audioStreamIndex);

            AVCodec* videoCodec = null;
            var videoStreamIndex = ffmpeg.av_find_best_stream(
                videoFormatContext,
                AVMediaType.AVMEDIA_TYPE_VIDEO,
                -1,
                -1,
                &videoCodec,
                0);
            VideoStream = videoStreamIndex < 0
                ? null
                : new VideoStream(videoFormatContext, videoCodec, videoStreamIndex);
        }
        catch
        {
            if (_audioFormatContext != null)
                ffmpeg.avformat_close_input(&_audioFormatContext);
            if (_videoFormatContext != null)
                ffmpeg.avformat_close_input(&_videoFormatContext);
            throw;
        }
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;
      
        var _audioFormatContext = audioFormatContext;
        ffmpeg.avformat_close_input(&_audioFormatContext);
        
        var _videoFormatContext = videoFormatContext;
        ffmpeg.avformat_close_input(&_videoFormatContext);
    
        GC.SuppressFinalize(this);
    }
}
