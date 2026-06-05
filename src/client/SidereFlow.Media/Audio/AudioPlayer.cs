using SidereFlow.Media.Output;

namespace SidereFlow.Media.Audio;

public class AudioPlayer : IDisposable
{
    private readonly AudioDecoder decoder;
    private readonly AudioOutput output;
    private readonly Lock positionLock = new();
    private readonly TimeSpan totalTime;

    private TimeSpan playbackBaseTime;
    private bool disposed;

    public static string?[] ScanDevices() => AudioDevice.ScanDevices();

    public static void SubsystemInit() => AudioDeviceSubsystem.Init();
    public static void SubsystemQuit() => AudioDeviceSubsystem.Quit();
    
    public AudioPlayer(
        string pathAudio,
        string? pathLyrics,
        string? device)
    {
        _ = pathLyrics;

        decoder = new AudioDecoder(pathAudio);
        totalTime = decoder.GetTotalTime();
        output = new AudioOutput(
            provider: decoder,
            options: new AudioOutputOptions()
            {
                DeviceName = device,
            });
    }

    public void Start()
    {
        ThrowIfDisposed();
        output.Start();
    }

    public void Pause()
    {
        ThrowIfDisposed();
        output.Pause();
    }

    public void Stop()
    {
        ThrowIfDisposed();
        output.Pause();
        TimeMoveTo(TimeSpan.Zero);
    }

    public TimeSpan TimeTotal()
    {
        ThrowIfDisposed();
        return totalTime;
    }

    public TimeSpan TimeCurrent()
    {
        ThrowIfDisposed();

        lock (positionLock)
        {
            var current = playbackBaseTime + BytesToTime(output.BytesCommit);
            return ClampToDuration(current);
        }
    }

    public void TimeMoveTo(TimeSpan time)
    {
        ThrowIfDisposed();

        lock (positionLock)
        {
            var actual = TimeSpan.Zero;
            output.Seek(() => actual = decoder.Seek(time));
            playbackBaseTime = actual;
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        output.Dispose();
        decoder.Dispose();
        GC.SuppressFinalize(this);
    }

    private TimeSpan BytesToTime(ulong bytes)
    {
        var byteRate = (decimal)decoder.OutputFormat.SampleRate * decoder.OutputFormat.BlockAlign;
        if (byteRate <= 0)
            return TimeSpan.Zero;

        var ticks = (decimal)bytes * TimeSpan.TicksPerSecond / byteRate;
        if (ticks <= 0)
            return TimeSpan.Zero;

        if (ticks >= long.MaxValue)
            return TimeSpan.MaxValue;

        return TimeSpan.FromTicks((long)ticks);
    }

    private TimeSpan ClampToDuration(TimeSpan time)
    {
        if (time <= TimeSpan.Zero)
            return TimeSpan.Zero;

        if (totalTime > TimeSpan.Zero && time >= totalTime)
            return totalTime;

        return time;
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioPlayer));
    }
}
