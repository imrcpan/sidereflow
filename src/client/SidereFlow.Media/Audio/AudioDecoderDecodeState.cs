namespace SidereFlow.Media.Audio;

/*
 * AudioDecoderDecodeState - 记录解码推进过程中的状态机布尔状态
 *
 * 这些状态不是 FFmpeg 对象本身的字段，而是本项目在驱动 send/receive/read/drain
 * 这套流程时，用来描述“当前推进到了哪一阶段”的控制状态。
 */
internal sealed class AudioDecoderDecodeState
{
    /*
     * InputExhausted = true 表示输入容器中的压缩包已经全部读完。
     *
     * 一旦这个标志成立，后续就不再尝试 av_read_frame，
     * 而是进入“给解码器发 flush 信号并排空尾部数据”的阶段。
     */
    public bool InputExhausted { get; set; }

    /*
     * FlushPacketSent = true 表示已经向解码器发送过 null packet。
     *
     * 这个标志非常重要，因为 flush 只能在“输入耗尽后”做一次状态切换，
     * 不应该在每次 EAGAIN 时无限重复发送。
     */
    public bool FlushPacketSent { get; set; }

    /*
     * EndOfStream = true 表示整个解码管线已经彻底没有更多 PCM 可输出：
     * - 输入文件读完
     * - 解码器内部缓存排空
     * - 重采样器内部延迟样本也已排空
     */
    public bool EndOfStream { get; set; }
}
