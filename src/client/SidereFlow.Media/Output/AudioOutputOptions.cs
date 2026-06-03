namespace SidereFlow.Media.Output;

internal sealed record AudioOutputOptions
{
    public ushort DeviceBufferFrames { get; init; } = 4096;

    public int TargetBufferMilliseconds { get; init; } = 120;

    public string? DeviceName { get; init; }

    public void Validate()
    {
        if (DeviceBufferFrames == 0)
            throw new ArgumentOutOfRangeException(nameof(DeviceBufferFrames));

        if (TargetBufferMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(TargetBufferMilliseconds));
    }
}
