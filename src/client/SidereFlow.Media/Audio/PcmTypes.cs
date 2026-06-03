namespace SidereFlow.Media.Audio;

public readonly record struct PcmFormat(
    int SampleRate,
    int Channels,
    PcmSampleFormat SampleFormat,
    bool IsInterleaved = true)
{
    public int BytesPerSample => SampleFormat switch
    {
        PcmSampleFormat.U8 => 1,
        PcmSampleFormat.S16 => 2,
        PcmSampleFormat.S24 => 3,
        PcmSampleFormat.S32 => 4,
        PcmSampleFormat.F32 => 4,
        PcmSampleFormat.F64 => 8,
        _ => 0,
    };

    public int BlockAlign => Channels * BytesPerSample;

    public void Validate()
    {
        if (SampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(SampleRate));

        if (Channels <= 0 || Channels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(Channels));

        if (SampleFormat == PcmSampleFormat.Unknown || BytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(SampleFormat));
    }
}

public enum PcmSampleFormat
{
    Unknown = 0,
    U8,
    S16,
    S24,
    S32,
    F32,
    F64,
}

/*
 * IPcmProvider - pull-style PcmFormat byte stream
 *
 * This interface represents already-prepared PCM output bytes, not a specific
 * decoder, container format, resampler, or third-party object. Callers only
 * need to know the stream's fixed output format and how to keep pulling bytes
 * from it.
 *
 * Every byte returned by Read() must be explainable by Format: sample rate says
 * how many sampling moments exist per second, channel count says how many
 * channels exist in each sampling moment, sample format says how many bytes one
 * channel sample occupies and how its bits should be interpreted, and
 * IsInterleaved says whether multi-channel samples are laid out interleaved or
 * in separate planes.
 *
 * One IPcmProvider instance must represent one logical audio stream, and its
 * output format must remain stable for the whole lifetime of that instance. If
 * a format change is required, create a new provider instead of changing the
 * format in the middle of the stream.
 *
 * This is a pull model. The caller owns the destination buffer and repeatedly
 * asks the provider to write as many bytes as are currently available.
 *
 * Unless an implementation says otherwise, assume this interface is not thread
 * safe. Do not call Read(), IsEndOfStream, or Dispose() concurrently on the
 * same instance.
 *
 * Because this interface inherits IDisposable, implementations are expected to
 * own resources such as files, native decoders, staging buffers, or device
 * handles. Callers should dispose the instance explicitly when finished.
 */
public interface IPcmProvider : IDisposable
{
    /*
     * Fixed output format for all bytes produced by this provider.
     *
     * Callers use this to configure playback devices, size buffers, and perform
     * sample-frame alignment. One sample frame means all channel data for one
     * sampling moment, and its byte size is Format.BlockAlign.
     *
     * This value must not change during the lifetime of the provider.
     */
    PcmFormat Format { get; }

    /*
     * True only when the stream is completely exhausted and no new PCM bytes
     * can appear in future reads.
     *
     * A short read does not automatically mean end-of-stream. Callers must
     * combine the byte count returned by Read() with this flag.
     */
    bool IsEndOfStream { get; }

    /*
     * Pull as many PCM bytes as possible into destination and return the actual
     * number of bytes written.
     *
     * Contract:
     * - The return value is a byte count, not a sample count and not a frame count.
     * - bytesRead / Format.BlockAlign gives the number of complete sample frames.
     * - destination should normally be sized to a multiple of Format.BlockAlign.
     * - The implementation should return either 0 or a whole-frame byte count.
     * - A return value smaller than destination.Length is allowed.
     * - A return value of 0 means no bytes are currently returned; callers must
     *   check IsEndOfStream to decide whether the stream is finished.
     *
     * The provider must write directly into destination and must not keep a
     * reference to the caller's buffer after returning.
     *
     * Implementations may perform file I/O, decoding, resampling, or format
     * conversion inside this call, so callers must not assume it is a trivial
     * non-blocking memory copy.
     *
     * Implementations should throw ObjectDisposedException after disposal, and
     * may throw ArgumentException if destination length violates alignment or
     * other documented implementation requirements.
     */
    int Read(Span<byte> destination);
}
