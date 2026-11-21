using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;
using SidereFlow.Playback.Audio;
using SidereFlow.Playback.Decode;
using SidereFlow.Playback.Video;

namespace SidereFlow.Playback;

public class MediaPlayer : IAsyncDisposable
{
    private static readonly Logger logger = Logger.GetDefault();

    public readonly AudioPlayer AudioPlayer;
    public readonly VideoPlayer? VideoPlayer;

    public MediaPlayer(
        string filepath,
        string[] pathLyrics,
        string? device,
        Action? onAudioEnd,
        Action<FFmpegRgb888x>? frameRender,
        bool disableVideo)
    {
        var context = new MediaContext(filepath);
        if (context.AudioStream == null)
            throw new FormatException("Media source does not contain audio stream.");
        AudioPlayer = new AudioPlayer(context, pathLyrics, device, onAudioEnd);
        VideoPlayer = disableVideo || context.VideoStream == null
            ? null
            : new VideoPlayer(context, frameRender, AudioPlayer.GetOutputDuration);
    }

    public static byte[]? ReadCover(string filepath)
        => FFmpegInfoReader.ReadCover(filepath);

    private readonly PerfItem perfSeek = PerfMeasurer.Get(
        "SidereFlow.Playback.Seek");

    private readonly PerfItem perfSeekVideo = PerfMeasurer.Get(
        "SidereFlow.Playback.Seek.Video");

    public async Task SeekAsync(TimeSpan time, CancellationToken cancelToken)
    {
        perfSeek.Start();
        AudioPlayer.SeekAndStop(time);
        if (VideoPlayer != null)
        {
            perfSeekVideo.Start();
            await VideoPlayer.SeekAsync(time, cancelToken);
            if (!cancelToken.IsCancellationRequested)
                perfSeekVideo.End();
        }
        AudioPlayer.SeekContinue();
        if (!cancelToken.IsCancellationRequested)
            perfSeek.End();
    }

    public async ValueTask DisposeAsync()
    {
        AudioPlayer.Dispose();
        if (VideoPlayer != null)
            await VideoPlayer.DisposeAsync();
    }
}
