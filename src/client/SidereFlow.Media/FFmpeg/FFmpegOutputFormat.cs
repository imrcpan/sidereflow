using FFmpeg.AutoGen;

namespace SidereFlow.Media.FFmpeg;

internal readonly record struct FFmpegOutputFormat(
    int SampleRate,
    int Channels,
    AVSampleFormat SampleFormat,
    int BytesPerSample)
{
    public int BlockAlign => Channels * BytesPerSample;
}
