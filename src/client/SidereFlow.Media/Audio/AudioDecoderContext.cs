using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal static unsafe class AudioDecoderContextUnsafeBuilder
{
    public static void BuildCodecContext(
        string filepath,
        FFmpegFormatContext formatContext,
        out FFmpegCodecContext codecContext,
        out int streamIndex)
    {
        streamIndex = formatContext.FindBestAudioStream(out var codec);
        FFmpegError.ThrowIfError(
            streamIndex,
            $"find audio stream for file <{filepath}>");

        if (codec == null)
            throw new InvalidOperationException($"No decoder found for file <{filepath}>.");

        var audioStream = formatContext.GetStream(streamIndex);
        codecContext = new FFmpegCodecContext(codec);
        codecContext.ApplyCodecParameters(audioStream->codecpar);
        codecContext.EnsureAudioChannelLayout(audioStream->codecpar);
        codecContext.Open(codec);
    }
}

internal class AudioDecoderContext : IDisposable
{
    public AudioDecoderContext(
        string filepath,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat)
    {
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new InvalidOperationException(
                $"Unsupported output sample format: {outputSampleFormat}.");
        try
        {
            FormatContext = new FFmpegFormatContext(filepath);

            AudioDecoderContextUnsafeBuilder.BuildCodecContext(
                filepath, FormatContext,
                out var codecContext, out var streamIndex);
            CodecContext = codecContext;

            Packet = new FFmpegPacket();
            Frame = new FFmpegFrame();

            ResampleContext = new FFmpegSwrContext(
                CodecContext,
                outputSampleRate,
                outputChannels,
                outputSampleFormat);

            AudioStreamIndex = streamIndex;
            OutputFormat = new AudioDecoderOutputFormat(
                outputSampleRate,
                outputChannels,
                outputSampleFormat,
                bytesPerSample);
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
    public long LastAvailablePacketPts { get; set; }
    public FFmpegFrame Frame { get; }
    public TimeSpan LastAvailableFrameTime { get; set; }
    public TimeSpan LastAvailableNoZeroFrameTime { get; set; }
    public AudioDecoderOutputFormat OutputFormat { get; }

    public FFmpegFormatContext FormatContext { get; }
    public FFmpegCodecContext CodecContext { get; }
    public FFmpegSwrContext ResampleContext { get; }

    private bool disposed;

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
}
