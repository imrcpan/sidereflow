using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

public sealed class AudioDeviceInfo
{
    public AudioDeviceInfo(
        int? deviceIndex,
        string? name,
        string displayName,
        bool isSystemDefault,
        string? driverName,
        bool probeSucceeded,
        string? probeErrorMessage,
        AudioDecoderOutputFormat? outputFormat,
        ushort bufferFrames,
        uint bufferBytes)
    {
        DeviceIndex = deviceIndex;
        Name = name;
        DisplayName = displayName;
        IsSystemDefault = isSystemDefault;
        DriverName = driverName;
        ProbeSucceeded = probeSucceeded;
        ProbeErrorMessage = probeErrorMessage;
        OutputFormat = outputFormat;
        BufferFrames = bufferFrames;
        BufferBytes = bufferBytes;
    }

    public int? DeviceIndex { get; }

    public string? Name { get; }

    public string DisplayName { get; }

    public bool IsSystemDefault { get; }

    public string? DriverName { get; }

    public bool ProbeSucceeded { get; }

    public string? ProbeErrorMessage { get; }

    public AudioDecoderOutputFormat? OutputFormat { get; }

    public ushort BufferFrames { get; }

    public uint BufferBytes { get; }
}
