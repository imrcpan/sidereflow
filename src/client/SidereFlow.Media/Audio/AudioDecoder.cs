using FFmpeg.AutoGen;
using SidereFlow.Infra.Logging;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal class AudioDecoder(
    string filepath,
    Logger logger,
    int outputSampleRate = 48000,
    int outputChannels = 2,
    AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16)
    : IPcmProvider
{
    private readonly AudioDecoderCore core = new(
        filepath,
        logger,
        outputSampleRate,
        outputChannels,
        outputSampleFormat);

    public PcmFormat PcmOutputFormat => new(
        core.OutputFormat.SampleRate,
        core.OutputFormat.Channels,
        FFmpegPcmMapper.ToPcmSampleFormat(core.OutputFormat.SampleFormat));

    public bool IsEndOfStream => core.IsEndOfStream;

    public int Read(Span<byte> dest) => core.Read(dest);

    public TimeSpan GetTotalTime() => core.GetTotalTime();

    public TimeSpan GetPacketTime() => core.GetPacketTime();

    public TimeSpan GetFrameTime() => core.GetFrameTime();

    public TimeSpan GetFrameNoZeroTime() => core.GetFrameNoZeroTime();

    public void Seek(TimeSpan time) => core.Seek(time);

    private bool disposed;

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        core.Dispose();
        GC.SuppressFinalize(this);
    }
}
