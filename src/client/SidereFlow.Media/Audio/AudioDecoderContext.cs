using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal unsafe class AudioDecoderContext : IDisposable
{
    private static readonly AVRational TimeSpanTimeBase = new()
    {
        num = 1,
        den = checked((int)TimeSpan.TicksPerSecond),
    };

    private static readonly AVRational AvTimeBase = new()
    {
        num = 1,
        den = ffmpeg.AV_TIME_BASE,
    };

    public AudioDecoderContext(
        string filepath,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat)
    {
        if (string.IsNullOrWhiteSpace(filepath))
            throw new ArgumentException("File path cannot be empty.", nameof(filepath));

        if (outputSampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSampleRate));

        if (outputChannels <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputChannels));

        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new InvalidOperationException(
                $"Unsupported output sample format: {outputSampleFormat}.");
        try
        {
            FormatContext = new FFmpegFormatContext(filepath);

            var streamIndex = FormatContext.FindBestAudioStream(out var codec);
            FfmpegError.ThrowIfError(
                streamIndex,
                $"find audio stream for file <{filepath}>");

            if (codec == null)
                throw new InvalidOperationException($"No decoder found for file <{filepath}>.");

            var audioStream = FormatContext.GetStream(streamIndex);
            CodecContext = new FFmpegCodecContext(codec);
            CodecContext.ApplyCodecParameters(audioStream->codecpar);
            CodecContext.EnsureAudioChannelLayout(audioStream->codecpar);
            CodecContext.Open(codec);

            Packet = new FFmpegPacket();
            Frame = new FFmpegFrame();

            ResampleContext = new FFmpegSwrContext(
                CodecContext,
                outputSampleRate,
                outputChannels,
                outputSampleFormat);

            AudioStreamIndex = streamIndex;
            audioStreamTimeBase = audioStream->time_base;
            OutputFormat = new AudioDecoderOutputFormat(
                outputSampleRate,
                outputChannels,
                outputSampleFormat,
                bytesPerSample);
            TotalTime = ResolveTotalTime(audioStream, FormatContext.pointer);
        }
        catch
        {
            // The release order must be the reverse of the dependency order.
            ResampleContext?.Dispose();
            Frame?.Dispose();
            Packet?.Dispose();
            CodecContext?.Dispose();
            FormatContext?.Dispose();
            throw;
        }
    }

    public int AudioStreamIndex { get; }
    public FFmpegPacket Packet { get; }
    public FFmpegFrame Frame { get; }
    public AudioDecoderOutputFormat OutputFormat { get; }
    public TimeSpan TotalTime { get; }

    public FFmpegFormatContext FormatContext { get; }
    public FFmpegCodecContext CodecContext { get; }
    public FFmpegSwrContext ResampleContext { get; }

    private readonly AVRational audioStreamTimeBase;

    private bool disposed;

    public TimeSpan Seek(TimeSpan position)
    {
        var normalized = NormalizeSeekPosition(position);
        var timestamp = ffmpeg.av_rescale_q(
            normalized.Ticks,
            TimeSpanTimeBase,
            audioStreamTimeBase);

        FormatContext.SeekFrame(
            AudioStreamIndex,
            timestamp,
            ffmpeg.AVSEEK_FLAG_BACKWARD | ffmpeg.AVSEEK_FLAG_ANY);

        return normalized;
    }

    public TimeSpan NormalizeSeekPosition(TimeSpan position)
    {
        if (position <= TimeSpan.Zero)
            return TimeSpan.Zero;

        if (TotalTime > TimeSpan.Zero && position >= TotalTime)
            return TotalTime;

        return position;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;

        // The release order must be the reverse of the dependency order.
        ResampleContext.Dispose();
        Frame.Dispose();
        Packet.Dispose();
        CodecContext.Dispose();
        FormatContext.Dispose();

        GC.SuppressFinalize(this);
    }

    private static TimeSpan ResolveTotalTime(AVStream* audioStream, AVFormatContext* formatContext)
    {
        if (audioStream->duration > 0 && audioStream->duration != ffmpeg.AV_NOPTS_VALUE)
            return TimestampToTimeSpan(audioStream->duration, audioStream->time_base);

        if (formatContext->duration > 0 && formatContext->duration != ffmpeg.AV_NOPTS_VALUE)
            return TimeSpan.FromTicks(ffmpeg.av_rescale_q(
                formatContext->duration,
                AvTimeBase,
                TimeSpanTimeBase));

        return TimeSpan.Zero;
    }

    private static TimeSpan TimestampToTimeSpan(long timestamp, AVRational timeBase)
    {
        if (timestamp <= 0)
            return TimeSpan.Zero;

        var ticks = ffmpeg.av_rescale_q(timestamp, timeBase, TimeSpanTimeBase);
        if (ticks <= 0)
            return TimeSpan.Zero;

        return TimeSpan.FromTicks(ticks);
    }
}
