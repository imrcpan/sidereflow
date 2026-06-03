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

/// <summary>
/// 表示一个可被调用方主动拉取的 PCM 音频字节流。
/// </summary>
/// <remarks>
/// <para>
/// 这个接口抽象的是“已经准备好输出的音频结果”，而不是某个特定的文件格式、解码器、重采样器或第三方库对象。
/// 调用方只需要关心两件事：当前流的固定格式是什么，以及如何持续把原始音频字节读出来。
/// </para>
/// <para>
/// 这里的 PCM 指未压缩的原始采样数据。一个提供者输出的每个字节都必须能通过 <see cref="Format"/> 被解释：
/// 采样率决定每秒有多少个采样时刻，声道数决定每个时刻包含多少个声道，采样格式决定每个声道样本占多少字节以及如何解释其二进制值，
/// <see cref="PcmFormat.IsInterleaved"/> 则决定多声道数据在内存中是交错排列还是分平面排列。
/// </para>
/// <para>
/// 这是一个“拉模型”（pull model）接口：调用方提供目标缓冲区，提供者把当前可用的 PCM 数据写进去。
/// 它不会主动推送数据，也不要求调用方了解底层数据来自文件解码、网络接收、实时合成还是其他来源。
/// </para>
/// <para>
/// 一个 <see cref="IPcmProvider"/> 实例在整个生命周期内必须表示同一条逻辑音频流，并且其输出格式必须保持稳定。
/// <see cref="Format"/> 一旦对外暴露，后续的读取过程中就不应再改变采样率、声道数、采样格式或交错方式；
/// 如果格式需要变化，应创建新的提供者实例，而不是让同一个实例在流中途切换格式。
/// </para>
/// <para>
/// 除非具体实现另外明确声明，否则应假定该接口不是线程安全的。
/// 同一个实例不应被多个线程并发调用 <see cref="Read(Span{byte})"/>、读取 <see cref="IsEndOfStream"/>，或与 <see cref="Dispose()"/> 并发交错使用。
/// </para>
/// <para>
/// 由于该接口继承自 <see cref="IDisposable"/>，通常意味着实现内部持有文件句柄、原生解码器、缓冲区或其他需要及时释放的资源。
/// 调用方在使用完毕后应显式释放实例；一旦释放，后续成员访问通常都应视为无效。
/// </para>
/// </remarks>
public interface IPcmProvider : IDisposable
{
    /// <summary>
    /// 获取当前输出流的固定 PCM 格式描述。
    /// </summary>
    /// <value>
    /// 该值描述后续 <see cref="Read(Span{byte})"/> 写出的字节应如何被解释，包括采样率、声道数、采样格式以及是否交错存储。
    /// </value>
    /// <remarks>
    /// <para>
    /// 调用方通常会用它来完成三类工作：配置播放设备、计算缓冲区大小、以及做采样帧对齐。
    /// 在 PCM 语义里，一个“采样帧”表示同一时刻全部声道的数据，它的字节大小等于 <c>Format.BlockAlign</c>。
    /// </para>
    /// <para>
    /// 这个属性应在对象整个生命周期内保持不变。
    /// 一旦读取已经开始，如果格式又发生变化，依赖固定对齐和固定设备参数的上层逻辑通常会立刻失效。
    /// </para>
    /// </remarks>
    PcmFormat Format { get; }

    /// <summary>
    /// 获取该提供者是否已经彻底到达流尾。
    /// </summary>
    /// <value>
    /// <see langword="true"/> 表示未来不会再产生新的 PCM 字节；<see langword="false"/> 表示后续仍可能继续读到数据。
    /// </value>
    /// <remarks>
    /// <para>
    /// 该属性表达的是“这条流是否已经彻底结束”，而不是“上一次读取是否把目标缓冲区写满”。
    /// 一次 <see cref="Read(Span{byte})"/> 返回值小于请求长度，并不必然表示结束；调用方应结合该返回值和本属性共同判断状态。
    /// </para>
    /// <para>
    /// 一旦该属性变为 <see langword="true"/>，后续读取应不再产生新的音频数据；通常随后对 <see cref="Read(Span{byte})"/> 的调用会稳定返回 <c>0</c>。
    /// </para>
    /// </remarks>
    bool IsEndOfStream { get; }

    /// <summary>
    /// 从当前流位置开始，将尽可能多的 PCM 字节写入 <paramref name="destination"/>，并返回实际写入的字节数。
    /// </summary>
    /// <param name="destination">
    /// 由调用方提供的目标缓冲区。
    /// 实现应直接把读取结果写入该缓冲区，不应保留它的引用，也不应依赖该缓冲区在方法返回后仍然可用。
    /// </param>
    /// <returns>
    /// 实际写入的字节数。
    /// 返回值可以小于 <paramref name="destination"/> 的长度；返回 <c>0</c> 表示当前没有可返回的数据，调用方应再结合 <see cref="IsEndOfStream"/> 判断这是否意味着流尾。
    /// </returns>
    /// <remarks>
    /// <para>
    /// 该方法返回的是“字节数”，不是“采样数”也不是“采样帧数”。
    /// 如果调用方需要把结果换算成采样帧数量，可使用 <c>bytesRead / Format.BlockAlign</c>。
    /// </para>
    /// <para>
    /// 为避免把一个采样帧拆成两半，调用方通常应保证 <paramref name="destination"/> 的长度是 <c>Format.BlockAlign</c> 的整数倍；
    /// 实现也应只返回 <c>0</c> 或 <c>Format.BlockAlign</c> 的整数倍。
    /// </para>
    /// <para>
    /// 该方法采用“尽力读取”语义：实现可以在目标缓冲区尚未写满时提前返回。
    /// 常见原因包括底层暂时没有更多数据、内部缓冲已经耗尽、或流已经结束。
    /// 如果调用方的目标是“尽量读满某个长度”，应自行循环调用，直到满足需求或 <see cref="IsEndOfStream"/> 变为 <see langword="true"/>。
    /// </para>
    /// <para>
    /// 该接口不承诺读取一定是非阻塞的。
    /// 某些实现可能会在一次调用中执行磁盘读取、解码、重采样、格式转换或其他计算，因此调用方不应默认这个方法是零成本、零等待的简单内存拷贝。
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">
    /// 对已释放的提供者继续调用此方法时，实现通常应抛出该异常。
    /// </exception>
    /// <exception cref="ArgumentException">
    /// 当 <paramref name="destination"/> 的长度不满足实现要求（例如不是 <c>Format.BlockAlign</c> 的整数倍）时，实现通常应抛出该异常。
    /// </exception>
    int Read(Span<byte> destination);
}
