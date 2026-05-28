using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

internal sealed unsafe class AudioDecoderPullReader : IDisposable
{
    private readonly FFmpegFormatContext formatContext;
    private readonly FFmpegCodecContext codecContext;
    private readonly FFmpegPacket packet;
    private readonly FFmpegFrame frame;
    private readonly FFmpegSwrContext resampleContext;
    private readonly int audioStreamIndex;

    private byte[] pendingBuffer = Array.Empty<byte>();
    private int pendingOffset;
    private int pendingLength;
    private bool inputExhausted;
    private bool flushPacketSent;
    private bool endOfStream;
    private bool disposed;

    public AudioDecoderPullReader(
        string filepath,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat,
        string? ffmpegRootPath)
    {
        if (string.IsNullOrWhiteSpace(filepath))
            throw new ArgumentException("File path cannot be empty.", nameof(filepath));
        if (outputSampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSampleRate));
        if (outputChannels <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputChannels));

        if (!string.IsNullOrWhiteSpace(ffmpegRootPath))
            ffmpeg.RootPath = ffmpegRootPath;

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

            formatContext = createdFormatContext;
            codecContext = createdCodecContext;
            packet = createdPacket;
            frame = createdFrame;
            resampleContext = createdResampleContext;
            audioStreamIndex = selectedAudioStreamIndex;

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

    public AudioDecoderOutputFormat OutputFormat { get; }

    public bool IsEndOfStream => endOfStream && PendingBytes == 0;

    public int ReadInto(Span<byte> destination)
    {
        ThrowIfDisposed();

        if (destination.Length == 0)
            return 0;
        if (destination.Length % OutputFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Destination length must align with block size {OutputFormat.BlockAlign}.",
                nameof(destination));

        var totalWritten = 0;
        while (totalWritten < destination.Length)
        {
            totalWritten += CopyFromPending(destination[totalWritten..]);
            if (totalWritten >= destination.Length)
                break;

            if (!TryDecodeNextChunk())
                break;
        }

        return totalWritten;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        pendingBuffer = Array.Empty<byte>();
        pendingOffset = 0;
        pendingLength = 0;
        resampleContext.Dispose();
        frame.Dispose();
        packet.Dispose();
        codecContext.Dispose();
        formatContext.Dispose();
        GC.SuppressFinalize(this);
    }

    private int PendingBytes => pendingLength - pendingOffset;

    private int CopyFromPending(Span<byte> destination)
    {
        if (PendingBytes <= 0)
            return 0;

        var bytesToCopy = Math.Min(destination.Length, PendingBytes);
        pendingBuffer.AsSpan(pendingOffset, bytesToCopy).CopyTo(destination);
        pendingOffset += bytesToCopy;

        if (pendingOffset >= pendingLength)
        {
            pendingBuffer = Array.Empty<byte>();
            pendingOffset = 0;
            pendingLength = 0;
        }

        return bytesToCopy;
    }

    private bool TryDecodeNextChunk()
    {
        while (true)
        {
            var receiveResult = codecContext.ReceiveFrame(frame);
            if (receiveResult >= 0)
            {
                try
                {
                    pendingBuffer = resampleContext.Convert(frame);
                    pendingOffset = 0;
                    pendingLength = pendingBuffer.Length;
                }
                finally
                {
                    frame.Unref();
                }

                if (pendingLength > 0)
                    return true;

                continue;
            }

            if (FfmpegError.IsEndOfFile(receiveResult))
            {
                pendingBuffer = resampleContext.Drain();
                pendingOffset = 0;
                pendingLength = pendingBuffer.Length;

                if (pendingLength > 0)
                    return true;

                endOfStream = true;
                return false;
            }

            if (!FfmpegError.IsAgain(receiveResult))
                FfmpegError.ThrowIfError(receiveResult, "receive decoded audio frame");

            if (!inputExhausted)
            {
                if (TryReadAndSendPacket())
                    continue;

                inputExhausted = true;
            }

            if (!flushPacketSent)
            {
                FfmpegError.ThrowIfError(
                    codecContext.SendPacket(null),
                    "flush audio decoder");
                flushPacketSent = true;
                continue;
            }

            pendingBuffer = resampleContext.Drain();
            pendingOffset = 0;
            pendingLength = pendingBuffer.Length;

            if (pendingLength > 0)
                return true;

            endOfStream = true;
            return false;
        }
    }

    private bool TryReadAndSendPacket()
    {
        while (true)
        {
            var readResult = formatContext.ReadFrame(packet);
            if (readResult < 0)
            {
                if (FfmpegError.IsEndOfFile(readResult))
                {
                    packet.Unref();
                    return false;
                }

                FfmpegError.ThrowIfError(readResult, "read next audio packet");
            }

            try
            {
                if (packet.pointer->stream_index != audioStreamIndex)
                    continue;

                var sendResult = codecContext.SendPacket(packet);
                if (FfmpegError.IsAgain(sendResult))
                    return true;

                FfmpegError.ThrowIfError(sendResult, "submit audio packet to decoder");
                return true;
            }
            finally
            {
                packet.Unref();
            }
        }
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderPullReader));
    }
}
