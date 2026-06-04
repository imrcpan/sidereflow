using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

public class AudioDeviceInfo(
    int? deviceIndex,
    string name,
    string displayName,
    bool isSystemDefault,
    string? driverName,
    bool probeSucceeded,
    string? probeErrorMessage,
    PcmFormat? outputFormat,
    ushort bufferFrames,
    uint bufferBytes)
{
    public int? DeviceIndex { get; } = deviceIndex;

    public string Name { get; } = name;

    public string DisplayName { get; } = displayName;

    public bool IsSystemDefault { get; } = isSystemDefault;

    public string? DriverName { get; } = driverName;

    public bool ProbeSucceeded { get; } = probeSucceeded;

    public string? ProbeErrorMessage { get; } = probeErrorMessage;

    public PcmFormat? OutputFormat { get; } = outputFormat;

    public ushort BufferFrames { get; } = bufferFrames;

    public uint BufferBytes { get; } = bufferBytes;
}
