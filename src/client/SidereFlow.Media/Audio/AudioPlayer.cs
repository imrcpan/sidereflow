using FFmpeg.AutoGen;
using SidereFlow.Infra.Logging;
using SidereFlow.Media.FFmpeg;
using SidereFlow.Media.Output;

namespace SidereFlow.Media.Audio;

public readonly record struct PlayerTimeProgress(
    TimeSpan Total,
    TimeSpan Current,
    TimeSpan OutputDuration,
    TimeSpan FileLoad,
    TimeSpan Decode)
{
}

public readonly record struct LyricProgress(
    LyricLine[] Lines,
    int CurrentIndex)
{
}

public class AudioPlayer : IDisposable
{
    public static string?[] ScanDevices()
    {
        if (!AudioDeviceSubsystem.HasInit)
            throw new Exception("AudioDeviceSubsystem has not initialized.");
        return AudioDevice.ScanDevices();
    }

    public static void SetFFmpegPath(string? path = null)
    {
        var appDir = AppDomain.CurrentDomain.BaseDirectory;
        ffmpeg.RootPath = Path.Combine(appDir, "ffmpeg");
    }

    public static byte[]? ReadCover(string path)
    {
        return FFmpegCoverReader.ReadCover(path);
    }

    public static void SubsystemInit() => AudioDeviceSubsystem.Init();

    public static void SubsystemQuit() => AudioDeviceSubsystem.Quit();

    private readonly AudioDecoder decoder;
    private readonly AudioOutput output;

    private readonly ReaderWriterLockSlim timeSeekLock = new();
    private TimeSpan timeSeek = TimeSpan.Zero;

    private readonly Lock playOperationLock = new();

    private readonly AudioLyrics? lyrics;

    public LyricProgress? GetLyricProgress(TimeSpan? time)
    {
        if (lyrics == null)
            return null;
        lyrics.Seek(time ?? GetTimeCurrent());
        return new LyricProgress(
            Lines: lyrics?.Lyrics ?? [],
            CurrentIndex: lyrics?.CurrentIndex ?? -1);
    }

    public AudioOutputState State => output.State;

    private readonly Logger logger;

    public AudioPlayer(
        string pathAudio,
        string[] pathLyrics,
        string device,
        Logger logger,
        Action? onAudioEnd)
    {
        this.logger = logger;
        logger.Info($"Load Audio <{pathAudio}>.");
        var audioInfo = FFmpegFileInfo.GetFileInfo(pathAudio);
        output = new AudioOutput(
            logger: logger,
            desiredFormat: audioInfo,
            options: new AudioOutputOptions()
            {
                DeviceName = device,
            });
        output.OnAudioEnd = onAudioEnd;
        logger.Info($"Output Format: {output.OutputFormat.ToString()}.");
        decoder = new AudioDecoder(
            filepath: pathAudio,
            logger: logger,
            outputSampleRate: output.OutputFormat.SampleRate,
            outputChannels: output.OutputFormat.Channels,
            outputSampleFormat: FFmpegPcmMapper.ToAVSampleFormat(output.OutputFormat.SampleFormat)
        );
        output.SetPcmProvider(decoder);
        foreach (var pathLyric in pathLyrics)
        {
            var instance = AudioLyrics.TryParse(pathLyric, logger);
            if (instance == null)
                continue;
            lyrics = instance;
            logger.Info($"Find lyric file <{pathLyric}>.");
            break;
        }
        if (lyrics == null)
            logger.Info("No lyrics found.");
    }

    public static string[]? FindPossibleLyrics(string audioAbsPath, Logger logger)
    {
        var filename = Path.GetFileName(audioAbsPath);
        var filenameWithoutExtension = Path.GetFileNameWithoutExtension(audioAbsPath);
        var dir = Path.GetDirectoryName(audioAbsPath);
        if (dir == null)
        {
            logger.Error($"FindPossibleLyrics Failed: Audio abs path <{audioAbsPath}> is invalid.");
            return null;
        }
        var lyrics = new List<string>();
        var path1 = Path.Combine(dir, filenameWithoutExtension) + ".lrc";
        if (File.Exists(path1))
            lyrics.Add(path1);
        var path2 = Path.Combine(dir, filename) + ".lrc";
        if (File.Exists(path2))
            lyrics.Add(path2);
        return lyrics.ToArray();
    }

    public void Start()
    {
        lock (playOperationLock)
        {
            output.Start();
        }
    }

    public void Pause()
    {
        lock (playOperationLock)
        {
            output.Pause();
        }
    }

    public void Stop()
    {
        lock (playOperationLock)
        {
            output.Stop();
        }
    }

    public Action? OnAudioEnd
    {
        get => output.OnAudioEnd;
        set => output.OnAudioEnd = value;
    }

    public TimeSpan GetTimeTotal()
    {
        return decoder.GetTotalTime();
    }

    private TimeSpan GetTimeCurrent()
    {
        timeSeekLock.EnterReadLock();
        var current = timeSeek + output.GetDuration();
        timeSeekLock.ExitReadLock();
        return current;
    }

    public PlayerTimeProgress GetTimeProgress()
    {
        return new PlayerTimeProgress(
            Total: GetTimeTotal(),
            Current: GetTimeCurrent(),
            OutputDuration: output.GetDuration(),
            FileLoad: decoder.GetPacketTime(),
            Decode: decoder.GetFrameTime());
    }

    public void Seek(TimeSpan time)
    {
        lock (playOperationLock)
        {
            // Then output commit count will not increase.
            output.PullingPause();
            output.ClearBuffer();

            decoder.Seek(time);

            // Carefully because it effects current play time.
            timeSeekLock.EnterWriteLock();
            timeSeek = time;
            output.ResetCommitCount();
            timeSeekLock.ExitWriteLock();

            output.PullingContinue();
        }
    }

    public void Dispose()
    {
        output.PullingPause();
        Stop();
        output.Dispose();
        decoder.Dispose();
        GC.SuppressFinalize(this);
    }
}
