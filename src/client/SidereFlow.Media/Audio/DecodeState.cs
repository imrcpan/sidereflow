namespace SidereFlow.Media.Audio;

internal class DecodeState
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
    public bool EndOfStream { get; set; }

    public void Reset()
    {
        InputExhausted = false;
        FlushPacketSent = false;
        EndOfStream = false;
    }
}
