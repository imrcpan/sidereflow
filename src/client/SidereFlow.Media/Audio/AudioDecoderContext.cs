using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal unsafe class AudioDecoderContext : IDisposable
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
    public FFmpegFrame Frame { get; }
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
