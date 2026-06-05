using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal sealed unsafe class AudioDecoderPipeline : IDisposable
{
    private bool disposed;

    public AudioDecoderPipeline(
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
            throw new InvalidOperationException($"Unsupported output sample format: {outputSampleFormat}.");

        FFmpegFormatContext? createdFormatContext = null;
        FFmpegCodecContext? createdCodecContext = null;
        FFmpegPacket? createdPacket = null;
        FFmpegFrame? createdFrame = null;
        FFmpegSwrContext? createdResampleContext = null;

        try
        {
            createdFormatContext = new FFmpegFormatContext(filepath);

            var selectedAudioStreamIndex = createdFormatContext.FindBestAudioStream(out var codec);
            FfmpegError.ThrowIfError(
                selectedAudioStreamIndex,
                $"find audio stream for '{filepath}'");

            if (codec == null)
                throw new InvalidOperationException($"No decoder found for '{filepath}'.");

            var audioStream = createdFormatContext.GetStream(selectedAudioStreamIndex);
            createdCodecContext = new FFmpegCodecContext(codec);
            createdCodecContext.ApplyCodecParameters(audioStream->codecpar);
            createdCodecContext.EnsureAudioChannelLayout(audioStream->codecpar);
            createdCodecContext.Open(codec);

            createdPacket = new FFmpegPacket();
            createdFrame = new FFmpegFrame();
            createdResampleContext = new FFmpegSwrContext(
                createdCodecContext,
                outputSampleRate,
                outputChannels,
                outputSampleFormat);

            FormatContext = createdFormatContext;
            CodecContext = createdCodecContext;
            Packet = createdPacket;
            Frame = createdFrame;
            ResampleContext = createdResampleContext;
            AudioStreamIndex = selectedAudioStreamIndex;
            OutputFormat = new AudioDecoderOutputFormat(
                outputSampleRate,
                outputChannels,
                outputSampleFormat,
                bytesPerSample);
        }
        catch
        {
            createdResampleContext?.Dispose();
            createdFrame?.Dispose();
            createdPacket?.Dispose();
            createdCodecContext?.Dispose();
            createdFormatContext?.Dispose();
            throw;
        }
    }

    public FFmpegFormatContext FormatContext { get; }

    public FFmpegCodecContext CodecContext { get; }

    public FFmpegPacket Packet { get; }

    public FFmpegFrame Frame { get; }

    public FFmpegSwrContext ResampleContext { get; }

    public int AudioStreamIndex { get; }

    public AudioDecoderOutputFormat OutputFormat { get; }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;

        ResampleContext.Dispose();
        Frame.Dispose();
        Packet.Dispose();
        CodecContext.Dispose();
        FormatContext.Dispose();
    }
}
