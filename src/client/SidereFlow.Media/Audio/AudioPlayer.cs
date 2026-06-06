using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;
using SidereFlow.Media.Output;

namespace SidereFlow.Media.Audio;

public class AudioPlayer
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

    public static void SubsystemInit() => AudioDeviceSubsystem.Init();

    public static void SubsystemQuit() => AudioDeviceSubsystem.Quit();

    private readonly AudioDecoder decoder;
    private readonly AudioOutput output;

    private readonly ReaderWriterLockSlim timeSeekLock = new();
    private TimeSpan timeSeek = TimeSpan.Zero;

    private readonly Lock playOperationLock = new();

    public AudioPlayer(
        string pathAudio,
        string? pathLyrics,
        string device)
    {
        var audioInfo = FFmpegFileInfo.GetFileInfo(pathAudio);
        output = new AudioOutput(
            desiredFormat: audioInfo,
            options: new AudioOutputOptions()
            {
                DeviceName = device,
            });
        decoder = new AudioDecoder(
            filepath: pathAudio,
            outputSampleRate: output.OutputFormat.SampleRate,
            outputChannels: output.OutputFormat.Channels,
            outputSampleFormat: FFmpegPcmMapper.ToAVSampleFormat(output.OutputFormat.SampleFormat)
        );
        output.SetPcmProvider(decoder);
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

    public TimeSpan TimeTotal()
    {
        return decoder.GetTotalTime();
    }

    public TimeSpan TimeCurrent()
    {
        timeSeekLock.EnterReadLock();
        var current = timeSeek + output.GetDuration();
        timeSeekLock.ExitReadLock();
        return current;
    }

    public TimeSpan TimeOutputDuration()
    {
        return output.GetDuration();
    }

    public TimeSpan TimeFileLoadCurrent()
    {
        return decoder.GetPacketTime();
    }

    public TimeSpan TimeDecodeCurrent()
    {
        return decoder.GetFrameTime();
    }

    public void Seek(TimeSpan time)
    {
        lock (playOperationLock)
        {
            output.PullingPause();
            // Then output commit count will not increase.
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
}
