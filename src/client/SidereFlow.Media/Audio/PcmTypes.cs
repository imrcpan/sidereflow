namespace SidereFlow.Media.Audio;

// PCM memory layout must be interleaved.
// SampleRate is in Hz.
public readonly record struct PcmFormat(
    int SampleRate,
    int Channels,
    PcmSampleFormat SampleFormat)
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
/*
 * IPcmProvider - 拉模型 PcmFormat 字节流
 *
 * 这个接口表示“已经准备好可输出的 PCM 原始字节”，而不是某个具体的
 * 解码器、容器格式、重采样器或第三方库对象。调用方只需要知道两件事：
 * 当前流的固定输出格式，以及如何持续从中拉取字节。
 *
 * Read() 返回的每一个字节都必须能由 Format 解释：采样率表示每秒有多少个
 * 采样时刻，声道数表示每个采样时刻包含多少个声道，采样格式表示单个声道样本
 * 占多少字节以及这些二进制位该如何解释，IsInterleaved 表示多声道样本在内存中
 * 是交错排布还是按平面分离排布。
 *
 * 一个 IPcmProvider 实例必须只代表一条逻辑音频流，并且它的输出格式在整个实例
 * 生命周期内都必须保持稳定。如果需要切换格式，应创建新的 provider，而不是在
 * 同一个流中途修改格式。
 *
 * 这是一个拉模型。目标缓冲区由调用方拥有，调用方通过重复调用来要求 provider
 * 尽可能写入当前可用的字节。
 *
 * 除非具体实现另外明确说明，否则应假定这个接口不是线程安全的。不要在同一个
 * 实例上并发调用 Read()、读取 IsEndOfStream，或与 Dispose() 并发交错使用。
 *
 * 由于这个接口继承 IDisposable，实现通常会持有文件、原生解码器、中间缓冲区或
 * 设备句柄等资源。调用方在使用完成后应显式释放该实例。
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
    /*
     * 该 provider 产生的所有字节所对应的固定输出格式。
     *
     * 调用方用它来配置播放设备、计算缓冲区大小以及做采样帧对齐。一个采样帧
     * 表示某一个采样时刻上全部声道的数据，它的字节大小等于 Format.BlockAlign。
     *
     * 这个值在 provider 的整个生命周期内都不允许变化。
     */
    PcmFormat Format { get; }

    /*
     * True only when the stream is completely exhausted and no new PCM bytes
     * can appear in future reads.
     *
     * A short read does not automatically mean end-of-stream. Callers must
     * combine the byte count returned by Read() with this flag.
     */
    /*
     * 仅当流已经彻底耗尽、后续读取不可能再产生新的 PCM 字节时才为 true。
     *
     * 一次短读并不自动等于到达流尾。调用方必须把 Read() 返回的字节数和这个
     * 标志结合起来一起判断。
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
    /*
     * 尽可能把当前可用的 PCM 字节拉取到 destination 中，并返回实际写入的
     * 字节数。
     *
     * 约定：
     * - 返回值是字节数，不是样本数，也不是采样帧数。
     * - bytesRead / Format.BlockAlign 可以得到完整采样帧的数量。
     * - destination 的长度通常应为 Format.BlockAlign 的整数倍。
     * - 实现应只返回 0 或完整采样帧对应的字节数。
     * - 返回值小于 destination.Length 是允许的。
     * - 返回值为 0 表示这次没有返回任何字节；调用方必须结合 IsEndOfStream
     *   来判断流是否已经结束。
     *
     * provider 必须直接把数据写入 destination，并且在返回后不得继续保留对
     * 调用方缓冲区的引用。
     *
     * 这个调用内部可能执行文件 I/O、解码、重采样或格式转换，因此调用方不能
     * 假设它只是一次简单的、非阻塞的内存拷贝。
     *
     * 在对象已释放后，实现应抛出 ObjectDisposedException；如果 destination
     * 长度违反对齐要求或其他实现规定，也可以抛出 ArgumentException。
     */
    int Read(Span<byte> destination);
}
