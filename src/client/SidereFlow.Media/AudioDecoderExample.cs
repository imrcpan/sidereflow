using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace SidereFlow.Media;

public readonly record struct AudioDecoderOutputFormat(
    int SampleRate,
    int Channels,
    AVSampleFormat SampleFormat,
    int BytesPerSample)
{
    public int BlockAlign => Channels * BytesPerSample;
}

public readonly record struct AudioDecoderChunk(
    byte[] Buffer,
    int Offset,
    int Length,
    bool IsEndOfStream)
{
    public ReadOnlyMemory<byte> Memory => Buffer.AsMemory(Offset, Length);

    public static AudioDecoderChunk EndOfStream { get; } = new(Array.Empty<byte>(), 0, 0, true);
}

public sealed unsafe class AudioDecoderExample : IDisposable
{
    private AVFormatContext* formatContext;
    private AVCodecContext* codecContext;
    private AVPacket* packet;
    private AVFrame* frame;
    private SwrContext* resampleContext;
    private readonly int audioStreamIndex;

    private byte[] pendingBuffer = Array.Empty<byte>();
    private int pendingOffset;
    private int pendingLength;
    private bool inputExhausted;
    private bool flushPacketSent;
    private bool endOfStream;
    private bool disposed;

    public AudioDecoderExample(
        string filepath,
        int outputSampleRate = 48000,
        int outputChannels = 2,
        AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,
        string? ffmpegRootPath = null)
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

        AVFormatContext* openedFormatContext = null;
        AVCodecContext* openedCodecContext = null;
        AVPacket* allocatedPacket = null;
        AVFrame* allocatedFrame = null;
        SwrContext* allocatedResampleContext = null;

        try
        {
            ThrowIfError(
                ffmpeg.avformat_open_input(&openedFormatContext, filepath, null, null),
                $"open audio source '{filepath}'");

            ThrowIfError(
                ffmpeg.avformat_find_stream_info(openedFormatContext, null),
                $"read stream info for '{filepath}'");

            AVCodec* codec = null;
            var selectedAudioStreamIndex = ffmpeg.av_find_best_stream(
                openedFormatContext,
                AVMediaType.AVMEDIA_TYPE_AUDIO,
                -1,
                -1,
                &codec,
                0);
            ThrowIfError(selectedAudioStreamIndex, $"find audio stream for '{filepath}'");

            if (codec == null)
                throw new InvalidOperationException($"No decoder found for '{filepath}'.");

            var audioStream = openedFormatContext->streams[selectedAudioStreamIndex];
            openedCodecContext = ffmpeg.avcodec_alloc_context3(codec);
            if (openedCodecContext == null)
                throw new InvalidOperationException("Unable to allocate FFmpeg codec context.");

            ThrowIfError(
                ffmpeg.avcodec_parameters_to_context(openedCodecContext, audioStream->codecpar),
                "copy codec parameters into decoder context");

            EnsureInputChannelLayout(openedCodecContext, audioStream->codecpar);

            ThrowIfError(
                ffmpeg.avcodec_open2(openedCodecContext, codec, null),
                "open audio decoder");

            allocatedResampleContext = CreateResampleContext(
                openedCodecContext,
                outputSampleRate,
                outputChannels,
                outputSampleFormat);

            allocatedPacket = ffmpeg.av_packet_alloc();
            if (allocatedPacket == null)
                throw new InvalidOperationException("Unable to allocate FFmpeg packet.");

            allocatedFrame = ffmpeg.av_frame_alloc();
            if (allocatedFrame == null)
                throw new InvalidOperationException("Unable to allocate FFmpeg frame.");

            formatContext = openedFormatContext;
            codecContext = openedCodecContext;
            packet = allocatedPacket;
            frame = allocatedFrame;
            resampleContext = allocatedResampleContext;
            audioStreamIndex = selectedAudioStreamIndex;

            OutputFormat = new AudioDecoderOutputFormat(
                outputSampleRate,
                outputChannels,
                outputSampleFormat,
                bytesPerSample);
        }
        catch
        {
            FreeResampleContext(allocatedResampleContext);
            FreeFrame(allocatedFrame);
            FreePacket(allocatedPacket);
            FreeCodecContext(openedCodecContext);
            FreeFormatContext(openedFormatContext);
            throw;
        }
    }

    public AudioDecoderOutputFormat OutputFormat { get; }

    public bool IsEndOfStream => endOfStream && PendingBytes == 0;

    public AudioDecoderChunk ReadFrames(int requestedFrames)
    {
        if (requestedFrames <= 0)
            throw new ArgumentOutOfRangeException(nameof(requestedFrames));

        return ReadBytes(checked(requestedFrames * OutputFormat.BlockAlign));
    }

    public AudioDecoderChunk ReadBytes(int requestedBytes)
    {
        ThrowIfDisposed();

        if (requestedBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(requestedBytes));
        if (requestedBytes % OutputFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Requested bytes must align with block size {OutputFormat.BlockAlign}.",
                nameof(requestedBytes));

        if (IsEndOfStream)
            return AudioDecoderChunk.EndOfStream;

        var buffer = new byte[requestedBytes];
        var totalWritten = 0;

        while (totalWritten < requestedBytes)
        {
            totalWritten += CopyFromPending(buffer.AsSpan(totalWritten));
            if (totalWritten >= requestedBytes)
                break;

            if (!TryDecodeNextChunk())
                break;
        }

        if (totalWritten == 0 && IsEndOfStream)
            return AudioDecoderChunk.EndOfStream;

        if (totalWritten != buffer.Length)
            Array.Resize(ref buffer, totalWritten);

        return new AudioDecoderChunk(buffer, 0, totalWritten, IsEndOfStream);
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        pendingBuffer = Array.Empty<byte>();
        pendingOffset = 0;
        pendingLength = 0;

        FreeResampleContext(resampleContext);
        resampleContext = null;

        FreeFrame(frame);
        frame = null;

        FreePacket(packet);
        packet = null;

        FreeCodecContext(codecContext);
        codecContext = null;

        FreeFormatContext(formatContext);
        formatContext = null;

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
            var receiveResult = ffmpeg.avcodec_receive_frame(codecContext, frame);
            if (receiveResult >= 0)
            {
                pendingBuffer = ConvertFrame(frame);
                pendingOffset = 0;
                pendingLength = pendingBuffer.Length;
                ffmpeg.av_frame_unref(frame);

                if (pendingLength > 0)
                    return true;

                continue;
            }

            if (receiveResult == ffmpeg.AVERROR_EOF)
            {
                pendingBuffer = DrainResampleBuffer();
                pendingOffset = 0;
                pendingLength = pendingBuffer.Length;

                if (pendingLength > 0)
                    return true;

                endOfStream = true;
                return false;
            }

            if (receiveResult != ffmpeg.AVERROR(ffmpeg.EAGAIN))
                ThrowIfError(receiveResult, "receive decoded audio frame");

            if (!inputExhausted)
            {
                if (TryReadAndSendPacket())
                    continue;

                inputExhausted = true;
            }

            if (!flushPacketSent)
            {
                ThrowIfError(
                    ffmpeg.avcodec_send_packet(codecContext, null),
                    "flush audio decoder");
                flushPacketSent = true;
                continue;
            }

            pendingBuffer = DrainResampleBuffer();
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
            var readResult = ffmpeg.av_read_frame(formatContext, packet);
            if (readResult < 0)
            {
                if (readResult == ffmpeg.AVERROR_EOF)
                {
                    ffmpeg.av_packet_unref(packet);
                    return false;
                }

                ThrowIfError(readResult, "read next audio packet");
            }

            try
            {
                if (packet->stream_index != audioStreamIndex)
                    continue;

                var sendResult = ffmpeg.avcodec_send_packet(codecContext, packet);
                if (sendResult == ffmpeg.AVERROR(ffmpeg.EAGAIN))
                    return true;

                ThrowIfError(sendResult, "submit audio packet to decoder");
                return true;
            }
            finally
            {
                ffmpeg.av_packet_unref(packet);
            }
        }
    }

    private byte[] ConvertFrame(AVFrame* decodedFrame)
    {
        var outputSamples = ffmpeg.swr_get_out_samples(resampleContext, decodedFrame->nb_samples);
        if (outputSamples <= 0)
            return Array.Empty<byte>();

        byte** convertedData = null;
        var lineSize = 0;

        ThrowIfError(
            ffmpeg.av_samples_alloc_array_and_samples(
                &convertedData,
                &lineSize,
                OutputFormat.Channels,
                outputSamples,
                OutputFormat.SampleFormat,
                1),
            "allocate converted audio buffer");

        try
        {
            var convertedSamples = ffmpeg.swr_convert(
                resampleContext,
                convertedData,
                outputSamples,
                decodedFrame->extended_data,
                decodedFrame->nb_samples);
            ThrowIfError(convertedSamples, "resample decoded audio frame");

            if (convertedSamples == 0)
                return Array.Empty<byte>();

            var bufferSize = ffmpeg.av_samples_get_buffer_size(
                &lineSize,
                OutputFormat.Channels,
                convertedSamples,
                OutputFormat.SampleFormat,
                1);
            ThrowIfError(bufferSize, "measure converted audio buffer");

            var managedBuffer = new byte[bufferSize];
            Marshal.Copy((nint)convertedData[0], managedBuffer, 0, bufferSize);
            return managedBuffer;
        }
        finally
        {
            FreeAudioBuffer(convertedData);
        }
    }

    private byte[] DrainResampleBuffer()
    {
        var outputSamples = ffmpeg.swr_get_out_samples(resampleContext, 0);
        if (outputSamples <= 0)
            return Array.Empty<byte>();

        byte** convertedData = null;
        var lineSize = 0;

        ThrowIfError(
            ffmpeg.av_samples_alloc_array_and_samples(
                &convertedData,
                &lineSize,
                OutputFormat.Channels,
                outputSamples,
                OutputFormat.SampleFormat,
                1),
            "allocate drained audio buffer");

        try
        {
            var convertedSamples = ffmpeg.swr_convert(
                resampleContext,
                convertedData,
                outputSamples,
                null,
                0);
            ThrowIfError(convertedSamples, "drain resample buffer");

            if (convertedSamples == 0)
                return Array.Empty<byte>();

            var bufferSize = ffmpeg.av_samples_get_buffer_size(
                &lineSize,
                OutputFormat.Channels,
                convertedSamples,
                OutputFormat.SampleFormat,
                1);
            ThrowIfError(bufferSize, "measure drained audio buffer");

            var managedBuffer = new byte[bufferSize];
            Marshal.Copy((nint)convertedData[0], managedBuffer, 0, bufferSize);
            return managedBuffer;
        }
        finally
        {
            FreeAudioBuffer(convertedData);
        }
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderExample));
    }

    private static SwrContext* CreateResampleContext(
        AVCodecContext* sourceCodecContext,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat)
    {
        AVChannelLayout outputChannelLayout = default;

        ffmpeg.av_channel_layout_default(&outputChannelLayout, outputChannels);

        try
        {
            SwrContext* createdContext = null;

            ThrowIfError(
                ffmpeg.swr_alloc_set_opts2(
                    &createdContext,
                    &outputChannelLayout,
                    outputSampleFormat,
                    outputSampleRate,
                    &sourceCodecContext->ch_layout,
                    sourceCodecContext->sample_fmt,
                    sourceCodecContext->sample_rate,
                    0,
                    null),
                "create resample context");

            if (createdContext == null)
                throw new InvalidOperationException("Unable to allocate FFmpeg resample context.");

            ThrowIfError(ffmpeg.swr_init(createdContext), "initialize resample context");
            return createdContext;
        }
        finally
        {
            ffmpeg.av_channel_layout_uninit(&outputChannelLayout);
        }
    }

    private static void EnsureInputChannelLayout(AVCodecContext* sourceCodecContext, AVCodecParameters* codecParameters)
    {
        if (ffmpeg.av_channel_layout_check(&sourceCodecContext->ch_layout) != 0)
            return;

        var channels = sourceCodecContext->ch_layout.nb_channels;
        if (channels <= 0)
            channels = codecParameters->ch_layout.nb_channels;
        if (channels <= 0)
            throw new InvalidOperationException("Unable to determine source audio channel layout.");

        ffmpeg.av_channel_layout_default(&sourceCodecContext->ch_layout, channels);
    }

    private static void FreeAudioBuffer(byte** audioBuffer)
    {
        if (audioBuffer == null)
            return;

        if (audioBuffer[0] != null)
            ffmpeg.av_freep(&audioBuffer[0]);

        ffmpeg.av_freep(&audioBuffer);
    }

    private static void FreePacket(AVPacket* allocatedPacket)
    {
        if (allocatedPacket == null)
            return;

        ffmpeg.av_packet_free(&allocatedPacket);
    }

    private static void FreeFrame(AVFrame* allocatedFrame)
    {
        if (allocatedFrame == null)
            return;

        ffmpeg.av_frame_free(&allocatedFrame);
    }

    private static void FreeCodecContext(AVCodecContext* allocatedCodecContext)
    {
        if (allocatedCodecContext == null)
            return;

        ffmpeg.avcodec_free_context(&allocatedCodecContext);
    }

    private static void FreeFormatContext(AVFormatContext* openedFormatContext)
    {
        if (openedFormatContext == null)
            return;

        ffmpeg.avformat_close_input(&openedFormatContext);
    }

    private static void FreeResampleContext(SwrContext* createdContext)
    {
        if (createdContext == null)
            return;

        ffmpeg.swr_free(&createdContext);
    }

    private static void ThrowIfError(int errorCode, string action)
    {
        if (errorCode >= 0)
            return;

        throw new InvalidOperationException($"FFmpeg failed to {action}: {GetErrorMessage(errorCode)}");
    }

    private static string GetErrorMessage(int errorCode)
    {
        Span<byte> buffer = stackalloc byte[1024];
        fixed (byte* bufferPtr = buffer)
        {
            var result = ffmpeg.av_strerror(errorCode, bufferPtr, (ulong)buffer.Length);
            if (result < 0)
                return $"error code {errorCode}";

            return Marshal.PtrToStringAnsi((nint)bufferPtr) ?? $"error code {errorCode}";
        }
    }
}
