using FFmpeg.AutoGen;

namespace SidereFlow.Media.Output;

internal sealed record AudioOutputOptions
{
    public int PreferredSampleRate { get; init; } = 48000;

    public int PreferredChannels { get; init; } = 2;

    public AVSampleFormat OutputSampleFormat { get; init; } = AVSampleFormat.AV_SAMPLE_FMT_S16;

    public ushort DeviceBufferFrames { get; init; } = 4096;

    public int TargetBufferMilliseconds { get; init; } = 120;

    public string? FFmpegRootPath { get; init; }

    public string? DeviceName { get; init; }

    public void Validate()
    {
        if (PreferredSampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(PreferredSampleRate));

        if (PreferredChannels <= 0 || PreferredChannels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(PreferredChannels));

        if (DeviceBufferFrames == 0)
            throw new ArgumentOutOfRangeException(nameof(DeviceBufferFrames));

        if (TargetBufferMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(TargetBufferMilliseconds));
    }
}
