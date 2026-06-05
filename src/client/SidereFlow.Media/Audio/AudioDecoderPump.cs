using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

/*
 * AudioDecoderPump - 驱动 FFmpeg 解码状态机向前推进
 *
 * 这个类是整个重构后最“核心也最复杂”的部分。
 * 它负责把 FFmpeg 的推拉模型翻译成上层能理解的行为：
 * - 需要更多输入时去读 packet
 * - 解码器产出 frame 时做重采样
 * - 到 EOF 时先排空解码器，再排空重采样器
 * - 任何时刻只要拿到一段新的 PCM，就放进 pendingBuffer 交给上层继续消费
 *
 * 换句话说，AudioDecoderCore 只知道“我要数据”，而 AudioDecoderPump 知道
 * “为了产出下一段数据，需要按 FFmpeg 规则做哪些步骤”。
 */
internal sealed unsafe class AudioDecoderPump
{
    /*
     * pipeline 提供底层 FFmpeg 管线对象。
     */
    private readonly AudioDecoderPipeline pipeline;

    /*
     * pendingBuffer 用于接收本次 pump 推进后新产出的 PCM 数据。
     */
    private readonly AudioDecoderPendingBuffer pendingBuffer;

    /*
     * decodeState 保存当前状态机阶段，例如输入是否已耗尽、是否已 flush。
     */
    private readonly AudioDecoderDecodeState decodeState;

    public AudioDecoderPump(
        AudioDecoderPipeline pipeline,
        AudioDecoderPendingBuffer pendingBuffer,
        AudioDecoderDecodeState decodeState)
    {
        this.pipeline = pipeline;
        this.pendingBuffer = pendingBuffer;
        this.decodeState = decodeState;
    }

    /*
     * 推进状态机，目标是“尽可能产出下一段可交付给上层的 PCM 数据”。
     *
     * 返回值语义：
     * - true  : 成功拿到新的 PCM，已经写入 pendingBuffer
     * - false : 整个流已经彻底结束，再也不会有新 PCM 产出
     */
    public bool TryDecodeNextChunk()
    {
        while (true)
        {
            /*
             * 先尝试直接从解码器取 frame。
             * 这是 FFmpeg 推拉模型里“拉”的一侧：
             * 只有在解码器内部已经具备足够数据时，ReceiveFrame 才会立刻成功。
             */
            var receiveResult = pipeline.CodecContext.ReceiveFrame(pipeline.Frame);

            /*
             * 路径 1：成功拿到一帧原始音频。
             *
             * 这时要立刻重采样为目标 PCM，再把结果交给 pendingBuffer。
             */
            if (receiveResult >= 0)
            {
                try
                {
                    pendingBuffer.Replace(pipeline.ResampleContext.Convert(pipeline.Frame));
                }
                finally
                {
                    /*
                     * 不论 Convert 成功还是失败，都必须 unref 当前 frame。
                     * 否则 AVFrame 内部持有的 native buffer 引用不会释放。
                     */
                    pipeline.Frame.Unref();
                }

                /*
                 * 只要本次重采样得到了有效输出，就可以立即返回给上层。
                 * 若重采样结果为空，则继续推进状态机尝试下一帧。
                 */
                if (!pendingBuffer.IsEmpty)
                    return true;

                continue;
            }

            /*
             * 路径 2：解码器明确报告 EOF。
             *
             * 这里的 EOF 不是“文件刚读完”那么简单，
             * 而是解码器内部已经没有更多 frame 可吐出。
             * 但重采样器内部可能还挂着延迟样本，因此还要再 Drain 一次。
             */
            if (FfmpegError.IsEndOfFile(receiveResult))
            {
                pendingBuffer.Replace(pipeline.ResampleContext.Drain());
                if (!pendingBuffer.IsEmpty)
                    return true;

                decodeState.EndOfStream = true;
                return false;
            }

            /*
             * 路径 3：既不是 EOF 也不是 EAGAIN，那就是不可恢复错误。
             */
            if (!FfmpegError.IsAgain(receiveResult))
                FfmpegError.ThrowIfError(receiveResult, "receive decoded audio frame");

            /*
             * 路径 4：收到 EAGAIN。
             *
             * 这表示解码器暂时拿不出 frame，需要更多输入 packet。
             * 所以下一步要么继续从容器读包，要么在输入耗尽后执行 flush。
             */
            if (!decodeState.InputExhausted)
            {
                /*
                 * 只要成功读到一个可送入解码器的音频包，就回到循环开头再次 ReceiveFrame。
                 * 如果返回 false，则说明容器输入已经真正 EOF。
                 */
                if (TryReadAndSendPacket())
                    continue;

                decodeState.InputExhausted = true;
            }

            /*
             * 输入已经耗尽，但还没有给解码器发过 flush 信号。
             *
             * null packet 的作用是告诉解码器：
             * “不会再有新的压缩包了，把内部延迟帧全部吐出来”。
             */
            if (!decodeState.FlushPacketSent)
            {
                FfmpegError.ThrowIfError(
                    pipeline.CodecContext.SendPacket(null),
                    "flush audio decoder");
                decodeState.FlushPacketSent = true;
                continue;
            }

            /*
             * 到这里说明：
             * - 输入已耗尽
             * - flush 也发过了
             * - 但这轮 ReceiveFrame 仍然没有拿到新 frame
             *
             * 那最后再 drain 一次重采样器，看看是否还有尾部延迟样本没交付。
             */
            pendingBuffer.Replace(pipeline.ResampleContext.Drain());
            if (!pendingBuffer.IsEmpty)
                return true;

            /*
             * 走到这里，说明整个管线彻底排空。
             */
            decodeState.EndOfStream = true;
            return false;
        }
    }

    /*
     * 从容器中持续读取 packet，并把属于目标音频流的包送入解码器。
     *
     * 返回值语义：
     * - true  : 成功读取并尝试送入了一个音频包（包括解码器暂时 EAGAIN）
     * - false : 输入容器已经 EOF，没有更多 packet 可读
     */
    private bool TryReadAndSendPacket()
    {
        while (true)
        {
            /*
             * av_read_frame 读取“存储顺序上的下一个包”，它不保证一定是音频包。
             * 在多流容器里，这里拿到视频包、字幕包、其他音轨包都很正常。
             */
            var readResult = pipeline.FormatContext.ReadFrame(pipeline.Packet);
            if (readResult < 0)
            {
                /*
                 * EOF：输入容器已无更多 packet。
                 *
                 * 这里额外调用一次 Unref 是为了确保当前 packet 没有残留 native buffer。
                 */
                if (FfmpegError.IsEndOfFile(readResult))
                {
                    pipeline.Packet.Unref();
                    return false;
                }

                FfmpegError.ThrowIfError(readResult, "read next audio packet");
            }

            try
            {
                /*
                 * 过滤掉不属于目标音频流的包。
                 * 这些包对当前解码器没有意义，直接继续读下一个即可。
                 */
                if (pipeline.Packet.pointer->stream_index != pipeline.AudioStreamIndex)
                    continue;

                /*
                 * 尝试把音频包送入解码器。
                 *
                 * 若返回 EAGAIN，表示解码器当前输入队列已满，
                 * 需要先回到上层把输出 frame 消费掉，再继续送包。
                 * 这种情况并不是错误，因此这里仍然返回 true。
                 */
                var sendResult = pipeline.CodecContext.SendPacket(pipeline.Packet);
                if (FfmpegError.IsAgain(sendResult))
                    return true;

                FfmpegError.ThrowIfError(sendResult, "submit audio packet to decoder");
                return true;
            }
            finally
            {
                /*
                 * 只要 av_read_frame 成功拿到过 packet，就必须最终调用 Unref。
                 * 这样无论包被跳过、送入成功还是中途异常，都不会泄漏内部缓冲区。
                 */
                pipeline.Packet.Unref();
            }
        }
    }
}
