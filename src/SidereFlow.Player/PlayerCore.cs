using SidereFlow.Effects;
using SidereFlow.Infra.Logging;
using SidereFlow.MediaSource.Types;
using SidereFlow.Playback;
using SidereFlow.Playback.Audio;
using SidereFlow.Playback.Decode;
using SidereFlow.Playback.Output;

namespace SidereFlow.Player;

public class PlayerCore
{
    private readonly Logger logger = Logger.GetDefault();

    public void Init()
    {
        AudioPlayer.SubsystemInit();
    }

    public void Dispose()
    {
        AudioPlayer.SubsystemQuit();
    }

    public bool TryReadCover(string path, out byte[] cover)
    {
        try
        {
            var read = MediaPlayer.ReadCover(path);
            if (read == null)
            {
                logger.Info($"TryReadCover Failed: <Path={path}> No cover found.");
                cover = [];
                return false;
            }
            if (read.Length == 0)
            {
                logger.Info($"TryReadCover Failed: <Path={path}> Cover found do not has any byte.");
                cover = [];
                return false;
            }
            cover = read;
            return true;
        }
        catch (Exception ex)
        {
            logger.Error($"TryReadCover Error: <Path={path}> {ex.Message}");
            cover = [];
            return false;
        }
    }

    private MediaPlayer? media = null;

    public EffectManager? AudioEffectManager => media?.AudioPlayer.EffectManager;

    private readonly SemaphoreSlim mediaPlayerLock = new(1, 1);

    public async Task SetMediaAsync(
        string playlistPath, SourceItem? source)
    {
        await mediaPlayerLock.WaitAsync();
        try
        {
            if (media != null)
            {
                logger.Info("SetMedia: Dispose current player.");
                await media.DisposeAsync();
                media = null;
            }
            if (source == null)
            {
                logger.Info($"SetMedia: Current player set to null.");
                return;
            }
            try
            {
                var audioAbsPath = Path.Combine(playlistPath, source.RelativePath);
                var audioLyrics = AudioPlayer.FindPossibleLyrics(audioAbsPath);
                string? useDevice = null;
                MediaPlayer? mediaPlayer = null;
                foreach (var device in new string?[] { null }
                             .Concat(AudioPlayer.ScanDevices().Where(name => !string.IsNullOrWhiteSpace(name))))
                {
                    useDevice = device;
                    try
                    {
                        mediaPlayer = new MediaPlayer(
                        filepath: audioAbsPath,
                        pathLyrics: audioLyrics ?? [],
                        device: useDevice,
                        onAudioEnd: audioEndCallback,
                        frameRender: videoFrameRender,
                        disableVideo: source.Type != SourceType.Video);
                    }
                    catch (Exception ex)
                    {
                        logger.Error($"SetMedia: Cannot use audio device <{device ?? "System default"}>. {ex}");
                        useDevice = null;
                        mediaPlayer = null;
                        continue;
                    }
                    break;
                }
                if (mediaPlayer == null)
                    throw new NotSupportedException("No audio devices found.");
                logger.Info($"SetMedia: Using audio device <{useDevice ?? "System default"}>.");
                media = mediaPlayer;
                logger.Info($"SetMedia: Current player set to audio <{source.Filename}>.");
            }
            catch (Exception ex)
            {
                logger.Error($"SetMedia: {ex}");
                logger.Error($"SetMedia: Cannot set to audio <{source.Filename}>.");
                if (media != null)
                    await media.DisposeAsync();
                media = null;
            }
        }
        finally
        {
            mediaPlayerLock.Release();
        }
    }

    public async Task<bool> AudioPlayerCanPlayAsync(bool doLog = false)
    {
        await mediaPlayerLock.WaitAsync();
        try
        {
            if (media?.AudioPlayer == null)
            {
                if (doLog)
                    logger.Info("AudioPlayer Action: No player. Cannot play.");
                return false;
            }
            if (media?.AudioPlayer.State == AudioOutputState.Stopped ||
                media?.AudioPlayer.State == AudioOutputState.Disposed)
            {
                if (doLog)
                    logger.Info("AudioPlayer Action: Player released. Cannot play.");
                return false;
            }
            return true;
        }
        finally
        {
            mediaPlayerLock.Release();
        }
    }

    public async Task ToggleMediaPlayingStateAsync()
    {
        await mediaPlayerLock.WaitAsync();
        try
        {
            if (media?.AudioPlayer == null)
            {
                logger.Info("MediaPlayer Action: No audio player. No action.");
                return;
            }
            if (media.AudioPlayer.State == AudioOutputState.Paused
                || media.AudioPlayer.State == AudioOutputState.Created)
            {
                logger.Info("MediaPlayer Action: Start or continue.");
                media.AudioPlayer.Start();
                if (media.VideoPlayer != null)
                    await media.VideoPlayer.StartAsync();
                return;
            }
            if (media.AudioPlayer.State == AudioOutputState.Playing)
            {
                logger.Info("MediaPlayer Action: Pause.");
                media.AudioPlayer.Pause();
                media.VideoPlayer?.Pause();
                return;
            }
            logger.Info("AudioPlayer Action: Player released. No action.");
        }
        finally
        {
            mediaPlayerLock.Release();
        }
    }

    public async Task<bool> SeekByPercentAsync(double percent, CancellationToken cancelToken)
    {
        await mediaPlayerLock.WaitAsync(cancelToken);
        try
        {
            if (media == null)
            {
                logger.Info("MediaPlayer: No player. Cannot seek.");
                return false;
            }
            if (media.AudioPlayer.State == AudioOutputState.Stopped
                || media.AudioPlayer.State == AudioOutputState.Disposed)
            {
                logger.Info("MediaPlayer: Player released. Cannot seek.");
                return false;
            }
            var totalTime = media.AudioPlayer.GetTimeTotal();
            var totalTicks = totalTime.Ticks;
            var totalTimeString = GetProgressTimeStr(totalTime);
            var seekTicks = totalTicks * percent;
            var seekTime = TimeSpan.FromTicks((long)seekTicks);
            var seekTimeString = GetProgressTimeStr(seekTime);
            logger.Info($"MediaPlayer: Seek by percent {percent:F5} to {seekTimeString}/{totalTimeString}.");
            await media.SeekAsync(seekTime, cancelToken);
        }
        finally
        {
            mediaPlayerLock.Release();
        }
        return true;
    }

    public static string GetProgressTimeStr(TimeSpan? time, bool autoHideHour = true)
    {
        var t = time ?? TimeSpan.Zero;
        if (autoHideHour && Math.Floor(t.TotalHours) == 0)
            return $"{t.Minutes:D2}:{t.Seconds:D2}";
        return $"{Math.Floor(t.TotalHours):0}:{t.Minutes:D2}:{t.Seconds:D2}";
    }

    public static string ProgressZeroTimeStr { get; } = GetProgressTimeStr(null);

    public async Task<PlayerTimeProgress?> GetTimeProgressAsync()
    {
        await mediaPlayerLock.WaitAsync();
        var progress = media?.AudioPlayer.GetTimeProgress();
        mediaPlayerLock.Release();
        return progress;
    }

    public async Task<LyricProgress?> GetLyricProgressAsync(TimeSpan? time)
    {
        await mediaPlayerLock.WaitAsync();
        var progress = media?.AudioPlayer.GetLyricProgress(time);
        mediaPlayerLock.Release();
        return progress;
    }

    private Action? audioEndCallback = null;

    public async Task SetAudioEndCallback(Action callback)
    {
        await mediaPlayerLock.WaitAsync();
        audioEndCallback = callback;
        media?.AudioPlayer.OnAudioEnd = callback;
        mediaPlayerLock.Release();
    }

    private Action<FFmpegRgb888x>? videoFrameRender = null;

    public async Task SetVideoFrameRenderAsync(Action<FFmpegRgb888x>? render)
    {
        await mediaPlayerLock.WaitAsync();
        videoFrameRender = render;
        media?.VideoPlayer?.FrameRender = render;
        mediaPlayerLock.Release();
    }

    public async Task SetVolumeScalingAsync(double value)
    {
        await mediaPlayerLock.WaitAsync();
        media?.AudioPlayer.SetVolumeScaling(value);
        mediaPlayerLock.Release();
    }
}
