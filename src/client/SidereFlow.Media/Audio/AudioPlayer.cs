using SidereFlow.Media.Output;

namespace SidereFlow.Media.Audio;

public class AudioPlayer
{
    public static string?[] ScanDevices() => AudioDevice.ScanDevices();

    public static void SubsystemInit() => AudioDeviceSubsystem.Init();
    public static void SubsystemQuit() => AudioDeviceSubsystem.Quit();
    
    public AudioPlayer(
        string pathAudio,
        string? pathLyrics,
        string device)
    {
        var output = new AudioOutput(
            provider:,
            options: new AudioOutputOptions()
            {
                DeviceName = device.Name,
            });
    }

    public void Start()
    {
        throw new NotImplementedException();
    }

    public void Pause()
    {
        throw new NotImplementedException();
    }

    public void Stop()
    {
        throw new NotImplementedException();
    }

    public TimeSpan TimeTotal()
    {
        // unit: ms
        throw new NotImplementedException();
    }

    public TimeSpan TimeCurrent()
    {
        // unit: ms
        throw new NotImplementedException();
    }

    public void TimeMoveTo(TimeSpan time)
    {
        // unit: ms
        throw new NotImplementedException();
    }
}
