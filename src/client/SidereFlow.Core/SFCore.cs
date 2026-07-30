using SidereFlow.Core.Playlist;
using SidereFlow.Effects;
using SidereFlow.Infra.Logging;
using SidereFlow.Media.Audio;
using SidereFlow.Media.Output;

namespace SidereFlow.Core;

public class SFCore(Logger logger)
{
    public void Init()
    {
        AudioPlayer.SetFFmpegPath();
        AudioPlayer.SubsystemInit();
    }

    public void Dispose()
    {
        AudioPlayer.SubsystemQuit();
    }

    private readonly Dictionary<string, SourceMeta> sourceCache = [];

    public SourceMeta ScanPlaylistDir(
        string path,
        string? cacheKey, bool cacheIgnore)
    {
        if (cacheKey != null
            && !cacheIgnore
            && sourceCache.TryGetValue(cacheKey, out var metaCached))
            return metaCached;
        logger.Info($"Scanning playlist dir <{path}>.");
        var playlistScanner = new PlaylistFsScanner(logger);
        playlistScanner.Scan(path, 30,
            out var playlistItems, out var playlistTree);
        var meta = new SourceMeta(playlistItems, playlistTree);
        if (cacheKey != null)
            sourceCache[cacheKey] = meta;
        return meta;
    }

    public bool TryReadCover(string path, out byte[] cover)
    {
        try
        {
            var read = AudioPlayer.ReadCover(path);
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

    public PlaylistSearch PlaylistSearch { get; } = new(logger);

    private AudioPlayer? audioPlayer = null;
    public EffectManager? AudioEffectManager => audioPlayer?.EffectManager;
    private ReaderWriterLockSlim audioPlayerLock = new();

    public void SetAudioPlayer(
        string playlistPath, SourceItem? source)
    {
        audioPlayerLock.EnterWriteLock();
        try
        {
            if (audioPlayer != null)
            {
                logger.Info("SetAudioPlayer: Dispose current player.");
                audioPlayer.Dispose();
                audioPlayer = null;
            }
            if (source == null)
            {
                logger.Info($"SetAudioPlayer: Current player set to null.");
                return;
            }
            try
            {
                var audioAbsPath = Path.Combine(playlistPath, source.RelativePath);
                var audioLyrics = AudioPlayer.FindPossibleLyrics(audioAbsPath, logger);
                string? useDevice = null;
                foreach (var device in AudioPlayer.ScanDevices())
                {
                    if (device == null)
                        continue;
                    useDevice = device;
                    break;
                }
                if (useDevice == null)
                    throw new NotSupportedException("No audio devices found.");
                audioPlayer = new AudioPlayer(
                    pathAudio: audioAbsPath,
                    pathLyrics: audioLyrics ?? [],
                    device: useDevice,
                    logger: logger,
                    onAudioEnd: audioEndCallback);
                logger.Info($"SetAudioPlayer: Current player set to audio <{source.Filename}>.");
            }
            catch (Exception ex)
            {
                logger.Error($"SetAudioPlayer: {ex.Message}");
                logger.Error($"SetAudioPlayer: Cannot set to audio <{source.Filename}>.");
                audioPlayer?.Dispose();
                audioPlayer = null;
            }
        }
        finally
        {
            audioPlayerLock.ExitWriteLock();
        }
    }

    public bool AudioPlayerCanPlay(bool doLog = false)
    {
        audioPlayerLock.EnterReadLock();
        try
        {
            if (audioPlayer == null)
            {
                if (doLog)
                    logger.Info("AudioPlayer Action: No player. Cannot play.");
                return false;
            }
            if (audioPlayer.State == AudioOutputState.Stopped ||
                audioPlayer.State == AudioOutputState.Disposed)
            {
                if (doLog)
                    logger.Info("AudioPlayer Action: Player released. Cannot play.");
                return false;
            }
            return true;
        }
        finally
        {
            audioPlayerLock.ExitReadLock();
        }
    }

    public void ToggleAudioPlayerPlaying()
    {
        audioPlayerLock.EnterReadLock();
        try
        {
            if (audioPlayer == null)
            {
                logger.Info("AudioPlayer Action: No player. No action.");
                return;
            }
            if (audioPlayer.State == AudioOutputState.Paused
                || audioPlayer.State == AudioOutputState.Created)
            {
                logger.Info("AudioPlayer Action: Start or continue.");
                audioPlayer.Start();
                return;
            }
            if (audioPlayer.State == AudioOutputState.Playing)
            {
                logger.Info("AudioPlayer Action: Pause.");
                audioPlayer.Pause();
                return;
            }
            logger.Info("AudioPlayer Action: Player released. No action.");
        }
        finally
        {
            audioPlayerLock.ExitReadLock();
        }
    }

    public void SeekByPercent(double percent, out bool playerRequireReset)
    {
        audioPlayerLock.EnterReadLock();
        playerRequireReset = false;
        try
        {
            if (audioPlayer == null)
            {
                logger.Info("AudioPlayer: No player. Cannot seek.");
                return;
            }
            if (audioPlayer.State == AudioOutputState.Stopped
                || audioPlayer.State == AudioOutputState.Disposed)
            {
                playerRequireReset = true;
                logger.Info("AudioPlayer: Player released. Cannot seek.");
                return;
            }
            var totalTime = audioPlayer.GetTimeTotal();
            var totalTicks = totalTime.Ticks;
            var totalTimeString = GetProgressTimeStr(totalTime);
            var seekTicks = totalTicks * percent;
            var seekTime = TimeSpan.FromTicks((long)seekTicks);
            var seekTimeString = GetProgressTimeStr(seekTime);
            logger.Info($"AudioPlayer: Seek by percent {percent:F5} to {seekTimeString}/{totalTimeString}.");
            audioPlayer.Seek(seekTime);
        }
        finally
        {
            audioPlayerLock.ExitReadLock();
        }
    }

    public static string GetProgressTimeStr(TimeSpan? time, bool autoHideHour = true)
    {
        var t = time ?? TimeSpan.Zero;
        if (autoHideHour && Math.Floor(t.TotalHours) == 0)
            return $"{t.Minutes:D2}:{t.Seconds:D2}";
        return $"{Math.Floor(t.TotalHours):0}:{t.Minutes:D2}:{t.Seconds:D2}";
    }

    public static string ProgressZeroTimeStr { get; } = GetProgressTimeStr(null);

    public PlayerTimeProgress? GetTimeProgress()
    {
        audioPlayerLock.EnterReadLock();
        var progress = audioPlayer?.GetTimeProgress();
        audioPlayerLock.ExitReadLock();
        return progress;
    }

    public LyricProgress? GetLyricProgress(TimeSpan? time)
    {
        audioPlayerLock.EnterReadLock();
        var progress = audioPlayer?.GetLyricProgress(time);
        audioPlayerLock.ExitReadLock();
        return progress;
    }

    private Action? audioEndCallback = null;

    public void SetAudioEndCallback(Action callback)
    {
        audioPlayerLock.EnterReadLock();
        audioEndCallback = callback;
        audioPlayer?.OnAudioEnd = callback;
        audioPlayerLock.ExitReadLock();
    }

    public void SetVolumeScaling(double value)
    {
        audioPlayerLock.EnterReadLock();
        audioPlayer?.SetVolumeScaling(value);
        audioPlayerLock.ExitReadLock();
    }
}
