using FFmpeg.AutoGen;
using SidereFlow.Effects;
using SidereFlow.Infra.Logging;
using SidereFlow.Playback.Decode;
using SidereFlow.Playback.Output;

namespace SidereFlow.Playback.Audio;

public readonly record struct PlayerTimeProgress(
    TimeSpan Total,
    TimeSpan Current,
    TimeSpan OutputDuration,
    TimeSpan FileLoad,
    TimeSpan Decode);

public readonly record struct LyricProgress(
    LyricLine[] Lines,
    int CurrentIndex);

public class AudioPlayer : IDisposable
{
    public static string?[] ScanDevices()
    {
        if (!AudioDeviceSubsystem.HasInit)
            throw new Exception("AudioDeviceSubsystem has not initialized.");
        return AudioDevice.ScanDevices();
    }

    public static void SubsystemInit() => AudioDeviceSubsystem.Init();

    public static void SubsystemQuit() => AudioDeviceSubsystem.Quit();

    private readonly AudioDecoder decoder;
    private readonly AudioOutput output;
    private readonly AudioEffects effects;

    public EffectManager EffectManager => effects.EffectManager;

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

    public void SetVolumeScaling(double value)
        => output.SetVolumeScaling(value);

    public AudioOutputState State => output.State;

    private static readonly Logger logger = Logger.GetDefault();

    internal AudioPlayer(
        MediaContext context,
        string[] pathLyrics,
        string? device,
        Action? onAudioEnd)
    {
        if (context.AudioStream == null)
            throw new NullReferenceException();
        var audioFormat = context.AudioStream.Format;
        var desiredFormat = new PcmFormat(
            SampleRate: audioFormat.SampleRate,
            Channels: audioFormat.Channels,
            SampleFormat: PcmSampleFormat.F32);
        output = new AudioOutput(
            desiredFormat: desiredFormat,
            options: new AudioOutputOptions()
            {
                DeviceName = device,
            });
        output.OnAudioEnd = onAudioEnd;
        if (output.OutputFormat.SampleFormat != PcmSampleFormat.F32)
            throw new NotSupportedException("Target device does not support F32 format.");
        logger.Info($"Output Format: {output.OutputFormat.ToString()}.");
        decoder = new AudioDecoder(
            mediaContext: context,
            outputSampleRate: output.OutputFormat.SampleRate,
            outputChannels: output.OutputFormat.Channels,
            outputSampleFormat: PcmConvert.ToAVSampleFormat(output.OutputFormat.SampleFormat)
        );
        effects = new AudioEffects(decoder);
        output.SetEffectSource(effects);
        foreach (var pathLyric in pathLyrics)
        {
            var instance = AudioLyrics.TryParse(pathLyric);
            if (instance == null)
                continue;
            lyrics = instance;
            logger.Info($"Find lyric file <{pathLyric}>.");
            break;
        }
        if (lyrics == null)
            logger.Info("No lyrics found.");
    }

    public static string[]? FindPossibleLyrics(string audioAbsPath)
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
        return GetOutputDuration();
    }

    public TimeSpan GetOutputDuration()
    {
        timeSeekLock.EnterReadLock();
        var duration = timeSeek + output.GetDuration();
        timeSeekLock.ExitReadLock();
        return duration;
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

    public void SeekAndStop(TimeSpan time)
    {
        lock (playOperationLock)
        {
            // Then output commit count will not increase.
            // Do not pause output device in order to consume alignment tail.
            output.PullingPause();
            output.ClearBuffer();

            effects.Seek(time);

            // Carefully because it effects current play time.
            timeSeekLock.EnterWriteLock();
            timeSeek = time;
            output.ResetCommitCount();
            timeSeekLock.ExitWriteLock();
        }
    }

    public void SeekContinue()
    {
        output.PullingContinue();
    }

    public void Dispose()
    {
        output.PullingPause();
        Stop();
        output.Dispose();
        effects.Dispose();
        decoder.Dispose();
        GC.SuppressFinalize(this);
    }
}
