using FFmpeg.AutoGen;
using SidereFlow.Infra.Logging;
using SidereFlow.Playback.Decode;

namespace SidereFlow.Playback.Video;

internal class VideoDecoder : IDisposable
{
    private static readonly Logger logger = Logger.GetDefault();

    private readonly FFmpegCodecContext codecContext;
    private readonly DecoderContext decoderContext;
    private readonly Decoder decoder;

    private readonly VideoStream videoStream;

    internal VideoDecoder(MediaContext mediaContext, DecoderPerf decoderPerf)
    {
        if (mediaContext.VideoStream == null)
            throw new ArgumentNullException();
        videoStream = mediaContext.VideoStream;
        codecContext = FFmpegCodecContext.CreateVideoContext(mediaContext);
        decoderContext = new DecoderContext(codecContext, videoStream);
        decoder = new Decoder(decoderContext, decoderPerf);
    }

    public bool EndOfStream { get; private set; } = false;

    public void Decode(out TimeSpan startTime, out FFmpegFrame frame)
    {
        if (!decoder.TryDecodeFrame())
        {
            EndOfStream = true;
            startTime = TimeSpan.Zero;
            frame = decoderContext.Frame;
            return;
        }
        var timebase = decoderContext.StreamContext.GetTimebaseSec();
        startTime = decoderContext.Frame.GetFrameTime(timebase);
        frame = decoderContext.Frame;
    }

    public void Seek(TimeSpan time)
    {
        decoderContext.Packet.Unref();
        decoder.Clear();
        decoderContext.Frame.Unref();

        var timestamp = videoStream.GetSteamTimestamp(time);
        videoStream.SeekFrame(
            timestamp,
            ffmpeg.AVSEEK_FLAG_BACKWARD
        );

        codecContext.FlushBuffers();
        decoder.DecoderState.Reset();
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;

        decoderContext.Dispose();
        codecContext.Dispose();

        GC.SuppressFinalize(this);
    }
}
