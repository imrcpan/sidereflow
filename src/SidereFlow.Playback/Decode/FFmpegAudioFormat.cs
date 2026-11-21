using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

internal readonly record struct FFmpegAudioFormat(
    int SampleRate,
    int Channels,
    AVSampleFormat SampleFormat,
    int BytesPerSample)
{
    public int BlockAlign => Channels * BytesPerSample;
}
