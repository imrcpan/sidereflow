namespace SidereFlow.Media.Audio;

/*
 * AudioDecoderPendingBuffer - 保存“已解码但尚未被上层取走”的 PCM 数据
 *
 * 解码器单次产出的 PCM 大小通常和调用方单次 ReadInto 请求长度不一致。
 * 因此需要一个非常轻量的托管缓冲层：
 * - 当单次解码产出比调用方需求更多时，剩余数据放这里
 * - 当下一次读取开始时，优先从这里拷贝
 *
 * 这个类故意保持非常简单：只管理一个 byte[] 和两个游标，不引入复杂环形结构。
 * 因为这里的语义不是长期队列，而是“上一轮多出来的一小段尾巴”。
 */
internal sealed class AudioDecoderPendingBuffer
{
    /*
     * buffer 保存当前挂起的 PCM 数据。
     * 若为空数组，表示当前没有任何待消费数据。
     */
    private byte[] buffer = Array.Empty<byte>();

    /*
     * offset 指向下一次 CopyTo 应从 buffer 的哪个位置开始读。
     */
    private int offset;

    /*
     * length 表示 buffer 中当前有效数据总长度。
     * 有效区间始终是 [offset, length)。
     */
    private int length;

    /*
     * IsEmpty 用于快速判断 pending 是否已经完全被消费干净。
     */
    public bool IsEmpty => AvailableBytes == 0;

    /*
     * AvailableBytes 表示仍然可以被上层继续取走的字节数。
     */
    public int AvailableBytes => length - offset;

    /*
     * 把当前 pending 数据尽可能拷贝到 destination。
     *
     * 注意这里不会触发新的解码，只消费已有缓存。
     * 返回值表示本次实际复制了多少字节。
     */
    public int CopyTo(Span<byte> destination)
    {
        /*
         * 没有挂起数据时直接返回 0，由上层决定是否继续驱动解码。
         */
        if (AvailableBytes <= 0)
            return 0;

        /*
         * 只能复制“目标还能装多少”和“pending 还剩多少”中的较小值。
         */
        var bytesToCopy = Math.Min(destination.Length, AvailableBytes);
        buffer.AsSpan(offset, bytesToCopy).CopyTo(destination);
        offset += bytesToCopy;

        /*
         * 如果这次恰好把 pending 消费完了，就顺手清空内部状态，
         * 让后续 IsEmpty / AvailableBytes 判断更直接，也释放对原数组的引用。
         */
        if (offset >= length)
            Clear();

        return bytesToCopy;
    }

    /*
     * 用一段新的解码结果替换当前 pending 内容。
     *
     * 这里不是“追加”，而是“整体替换”：
     * 因为上层调用顺序保证只有在旧 pending 已经不够用时才会继续驱动解码，
     * 所以这里拿到的新数据天然就是“下一段待消费 PCM”。
     */
    public void Replace(byte[] source)
    {
        /*
         * 若新数据为空，等价于“当前没有任何待消费 PCM”。
         */
        if (source.Length == 0)
        {
            Clear();
            return;
        }

        buffer = source;
        offset = 0;
        length = source.Length;
    }

    /*
     * 清空 pending 状态。
     *
     * 这既用于流结束时的复位，也用于 Dispose 时释放托管数组引用。
     */
    public void Clear()
    {
        buffer = Array.Empty<byte>();
        offset = 0;
        length = 0;
    }
}
