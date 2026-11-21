using FFmpeg.AutoGen;
using SidereFlow.Playback.Decode;

namespace SidereFlow.Playback.Audio;

internal class AudioDecoder : IDisposable
{
    private readonly AudioDecoderOutput decodeOutput = new();
    private readonly FFmpegSwrContext resampleContext;

    private readonly FFmpegCodecContext codecContext;
    private readonly DecoderContext decoderContext;
    private readonly Decoder decoder;

    private readonly AudioStream audioStream;

    public AudioDecoder(
        MediaContext mediaContext,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat)
    {
        if (mediaContext.AudioStream == null)
            throw new ArgumentNullException();
        audioStream = mediaContext.AudioStream;
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new InvalidOperationException(
                $"Unsupported output sample format: {outputSampleFormat}.");
        codecContext = FFmpegCodecContext.CreateAudioContext(mediaContext);
        decoderContext = new DecoderContext(codecContext, audioStream);
        decoder = new Decoder(decoderContext);
        resampleContext = new FFmpegSwrContext(
            codecContext,
            outputSampleRate,
            outputChannels,
            outputSampleFormat);
        OutFormat = new FFmpegAudioFormat(
            outputSampleRate,
            outputChannels,
            outputSampleFormat,
            bytesPerSample);
    }

    public FFmpegAudioFormat OutFormat { get; private init; }

    public PcmFormat PcmOutputFormat => new(
        OutFormat.SampleRate,
        OutFormat.Channels,
        PcmConvert.ToPcmSampleFormat(OutFormat.SampleFormat));

    public bool IsEndOfStream => decoder.DecoderState.EndOfStream && decodeOutput.IsExhausted;

    // This function must not be called concurrently with seek.
    // These two functions are not thread-safe with respect to each other.
    public int Read(Span<byte> dest)
    {
        if (dest.Length == 0)
            return 0;

        if (dest.Length % OutFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Destination length must align with block size {OutFormat.BlockAlign}.");

        var copied = 0;
        while (true)
        {
            copied += decodeOutput.CopyTo(dest[copied..]);
            if (copied >= dest.Length)
                break;

            if (decoder.TryDecodeFrame())
            {
                var resample = resampleContext.Convert(decoderContext.Frame);
                decodeOutput.ResetTo(resample);
            }
            else
            {
                var resample = resampleContext.Drain();
                if (resample.Length == 0)
                    break;
                decodeOutput.ResetTo(resample);
            }
        }
        return copied;
    }

    public TimeSpan GetTotalTime()
    {
        return audioStream.GetDuration();
    }

    public TimeSpan GetPacketTime()
    {
        var pts = decoderContext.LastAvailablePacketPts;
        return audioStream.GetCurrentTime(pts);
    }

    public TimeSpan GetFrameTime()
    {
        return decoderContext.LastAvailableFrameTime;
    }

    public TimeSpan GetFrameNoZeroTime()
    {
        return decoderContext.LastAvailableNoZeroFrameTime;
    }

    public void Seek(TimeSpan time)
    {
        decodeOutput.Clear();
        decoderContext.Packet.Unref();
        decoder.Clear();
        decoderContext.Frame.Unref();

        var timestamp = audioStream.GetSteamTimestamp(time);
        audioStream.SeekFrame(
            timestamp,
            ffmpeg.AVSEEK_FLAG_BACKWARD
        );

        codecContext.FlushBuffers();
        resampleContext.Reset();
        decoder.DecoderState.Reset();
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;

        decodeOutput.Clear();
        resampleContext.Dispose();
        decoderContext.Dispose();
        codecContext.Dispose();

        GC.SuppressFinalize(this);
    }
}
