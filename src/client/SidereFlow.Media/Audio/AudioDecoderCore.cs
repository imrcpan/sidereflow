namespace SidereFlow.Media.Audio;

/*
 * AudioDecoderCore - 对外暴露“拉取 PCM 数据”语义的薄门面
 *
 * 这个类不再直接承载 FFmpeg 全部细节，而是只负责三件事：
 * 1. 组织解码管线对象（pipeline / pendingBuffer / decodeState / pump）
 * 2. 对外暴露 ReadInto、OutputFormat、IsEndOfStream 这些上层真正关心的能力
 * 3. 在读取时先消费本地 pending 数据，不够时再驱动底层 pump 继续解码
 *
 * 这样做的好处是：上层只把它当成一个“PCM 拉流器”，而不会被 FFmpeg 的
 * send/receive/read/drain 状态机细节淹没。
 */
internal sealed class AudioDecoderCore : IDisposable
{
    /*
     * pipeline 持有整个 FFmpeg 解码与重采样管线的原生资源。
     * 其中包括 format/codec/packet/frame/resample 等对象。
     */
    private readonly AudioDecoderPipeline pipeline;

    /*
     * pendingBuffer 用于缓存“已经解码出来、但本次 ReadInto 尚未全部取走”的 PCM 数据。
     *
     * 解码输出是按帧/块产生的，而调用方 ReadInto 的请求长度未必与单次解码产出完全一致，
     * 所以必须有一个中间暂存区来承接多余数据。
     */
    private readonly AudioDecoderPendingBuffer pendingBuffer = new();

    /*
     * decodeState 保存解码状态机运行过程中的几个关键布尔量。
     * 这些状态不属于 FFmpeg 原生资源本身，而属于本项目对解码流程的驱动状态。
     */
    private readonly AudioDecoderDecodeState decodeState = new();

    /*
     * pump 封装真正复杂的“驱动 FFmpeg 继续往前走”的逻辑。
     * AudioDecoderCore 自己不直接实现状态机，而是把它委托给专门的组件。
     */
    private readonly AudioDecoderPump pump;

    /*
     * disposed 用于保证 Dispose 幂等，并阻止释放后的继续读取。
     */
    private bool disposed;

    /*
     * 构造阶段只做对象装配，不在这里展开复杂的 FFmpeg 状态机细节。
     *
     * pipeline 负责建立底层原生资源；pump 负责消费 pipeline；
     * pendingBuffer / decodeState 则是解码过程中的托管状态。
     */
    public AudioDecoderCore(
        string filepath,
        int outputSampleRate,
        int outputChannels,
        FFmpeg.AutoGen.AVSampleFormat outputSampleFormat)
    {
        pipeline = new AudioDecoderPipeline(
            filepath,
            outputSampleRate,
            outputChannels,
            outputSampleFormat);
        pump = new AudioDecoderPump(pipeline, pendingBuffer, decodeState);
    }

    /*
     * 对外暴露的输出格式直接来自 pipeline。
     *
     * 这个格式表示：本解码器最终吐给调用方的 PCM 采样率、声道数、采样格式，
     * 也就是上层需要据此分配缓冲区并做 BlockAlign 对齐的格式。
     */
    public AudioDecoderOutputFormat OutputFormat => pipeline.OutputFormat;

    /*
     * 只有在底层状态机判定流结束，并且 pendingBuffer 也已经被完全消费完之后，
     * 才认为整个解码器真正到达流尾。
     *
     * 这样可以避免“底层 EOF 了，但本地还残留一小段已解码 PCM”时过早报告结束。
     */
    public bool IsEndOfStream => decodeState.EndOfStream && pendingBuffer.IsEmpty;

    /*
     * 从解码器中尽可能读取 PCM 数据到 destination。
     *
     * 行为分两层：
     * 1. 先从 pendingBuffer 里拿已经准备好的数据
     * 2. 如果还不够，就调用 pump 推动 FFmpeg 继续解码，直到拿满或流结束
     *
     * 这里的 destination 必须按完整采样帧对齐。原因是 PCM 最小有效单位不是任意字节，
     * 而是一个完整 sample frame（即一个采样时刻上所有声道组成的数据块）。
     */
    public int ReadInto(Span<byte> destination)
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderCore));

        /*
         * 空 Span 属于合法输入：调用方只是“试探性读取”时，直接返回 0 即可。
         */
        if (destination.Length == 0)
            return 0;

        /*
         * PCM 输出必须以完整采样帧为边界。
         * 如果调用方给出半帧长度，后续无论是拷贝还是播放都没有正确语义。
         */
        if (destination.Length % OutputFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Destination length must align with block size {OutputFormat.BlockAlign}.",
                nameof(destination));

        var totalWritten = 0;

        /*
         * 循环拉取，直到：
         * - destination 被填满；或
         * - pump 告知底层已无更多数据可解码。
         */
        while (totalWritten < destination.Length)
        {
            /*
             * 优先消费已存在的 pending 数据。
             * 这一步不会触发新的 FFmpeg 解码，只是把之前剩余的数据复制给调用方。
             */
            totalWritten += pendingBuffer.CopyTo(destination[totalWritten..]);
            if (totalWritten >= destination.Length)
                break;

            /*
             * pending 不够时，驱动底层状态机继续解码。
             * 如果 pump 返回 false，表示整个流已被彻底耗尽，没有更多可产出的 PCM。
             */
            if (!pump.TryDecodeNextChunk())
                break;
        }

        return totalWritten;
    }

    /*
     * 释放顺序上，pendingBuffer 只是托管状态，先清掉即可；
     * 真正关键的是 pipeline 中持有的 FFmpeg 原生资源，它们必须被及时释放。
     */
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;

        pendingBuffer.Clear();
        pipeline.Dispose();
        GC.SuppressFinalize(this);
    }
}
