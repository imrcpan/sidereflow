using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

/*
 * AudioDecoderPipeline - 封装一次音频解码所需的整条 FFmpeg 原生管线
 *
 * 这个类只回答一个问题：
 * “为了把某个音频文件解码并重采样成目标 PCM，需要持有哪些原生对象，以及它们如何初始化和释放？”
 *
 * 它不负责驱动状态机，不负责缓存输出，也不直接对外提供 ReadInto；
 * 它只是原生资源的拥有者与构建者。
 */
internal sealed unsafe class AudioDecoderPipeline : IDisposable
{
    /*
     * disposed 只用于保证 Dispose 幂等，避免重复释放 FFmpeg 资源。
     */
    private bool disposed;

    /*
     * 构造函数一次性完成整条解码管线搭建：
     * 1. 打开媒体文件并读取流信息
     * 2. 找到最佳音频流和对应解码器
     * 3. 创建并打开解码器上下文
     * 4. 创建复用的 packet / frame
     * 5. 创建重采样器，把源音频转换到目标输出格式
     *
     * 这里采用“局部变量逐步构建，成功后再整体转移所有权”的写法，
     * 这样中途任一步失败，都能在 catch 中精确回收已经创建的资源。
     */
    public AudioDecoderPipeline(
        string filepath,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat)
    {
        /*
         * filepath 为空白时没有任何解码意义；
         * outputSampleRate / outputChannels <= 0 则意味着目标输出格式本身非法。
         */
        if (string.IsNullOrWhiteSpace(filepath))
            throw new ArgumentException("File path cannot be empty.", nameof(filepath));
        if (outputSampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSampleRate));
        if (outputChannels <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputChannels));

        /*
         * 先用 FFmpeg 验证输出采样格式是否真的受支持。
         * 如果连“一个样本占几字节”都算不出来，就说明该格式不能用于后续输出。
         */
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new InvalidOperationException($"Unsupported output sample format: {outputSampleFormat}.");

        FFmpegFormatContext? createdFormatContext = null;
        FFmpegCodecContext? createdCodecContext = null;
        FFmpegPacket? createdPacket = null;
        FFmpegFrame? createdFrame = null;
        FFmpegSwrContext? createdResampleContext = null;

        try
        {
            /*
             * 第一步：打开媒体文件并读取流信息。
             * 这一层负责容器格式识别、流枚举和后续 packet 读取能力。
             */
            createdFormatContext = new FFmpegFormatContext(filepath);

            /*
             * 第二步：让 FFmpeg 选择“最佳音频流”。
             * 如果文件里同时有多条流（视频、字幕、多个音轨），这里只拿当前最合适的音频流。
             */
            var selectedAudioStreamIndex = createdFormatContext.FindBestAudioStream(out var codec);
            FfmpegError.ThrowIfError(
                selectedAudioStreamIndex,
                $"find audio stream for '{filepath}'");

            /*
             * 理论上 av_find_best_stream 成功时 codec 应该非空。
             * 这里保留防御性检查，避免底层异常状态变成更难排查的 native crash。
             */
            if (codec == null)
                throw new InvalidOperationException($"No decoder found for '{filepath}'.");

            /*
             * 第三步：建立解码器上下文。
             * 需要先把 AVStream/AVCodecParameters 上的参数拷到 codec context，
             * 再补全声道布局，最后真正打开解码器。
             */
            var audioStream = createdFormatContext.GetStream(selectedAudioStreamIndex);
            createdCodecContext = new FFmpegCodecContext(codec);
            createdCodecContext.ApplyCodecParameters(audioStream->codecpar);
            createdCodecContext.EnsureAudioChannelLayout(audioStream->codecpar);
            createdCodecContext.Open(codec);

            /*
             * 第四步：创建复用的 packet 和 frame。
             * 它们不会每次解码都重新分配，而是在整个生命周期中重复使用，
             * 这是 FFmpeg 的标准用法，也能显著减少原生分配开销。
             */
            createdPacket = new FFmpegPacket();
            createdFrame = new FFmpegFrame();

            /*
             * 第五步：创建重采样器。
             * 解码器吐出的源格式未必就是上层想要的目标格式，
             * 这里负责把源采样率/声道/采样格式统一变换为调用方指定的输出格式。
             */
            createdResampleContext = new FFmpegSwrContext(
                createdCodecContext,
                outputSampleRate,
                outputChannels,
                outputSampleFormat);

            /*
             * 到这里为止，整条管线已搭建成功，再统一转移所有权给当前实例的只读属性。
             */
            FormatContext = createdFormatContext;
            CodecContext = createdCodecContext;
            Packet = createdPacket;
            Frame = createdFrame;
            ResampleContext = createdResampleContext;
            AudioStreamIndex = selectedAudioStreamIndex;
            OutputFormat = new AudioDecoderOutputFormat(
                outputSampleRate,
                outputChannels,
                outputSampleFormat,
                bytesPerSample);
        }
        catch
        {
            /*
             * 构造过程若中途失败，Dispose 不会自动执行，
             * 所以这里必须手动按依赖逆序回收已经创建的对象。
             */
            createdResampleContext?.Dispose();
            createdFrame?.Dispose();
            createdPacket?.Dispose();
            createdCodecContext?.Dispose();
            createdFormatContext?.Dispose();
            throw;
        }
    }

    /*
     * 容器上下文：负责打开输入、枚举流、读取 packet。
     */
    public FFmpegFormatContext FormatContext { get; }

    /*
     * 解码器上下文：负责 avcodec_send_packet / avcodec_receive_frame。
     */
    public FFmpegCodecContext CodecContext { get; }

    /*
     * 复用的 AVPacket 包装对象，用于接收 av_read_frame 读出的压缩包。
     */
    public FFmpegPacket Packet { get; }

    /*
     * 复用的 AVFrame 包装对象，用于接收解码器吐出的原始音频帧。
     */
    public FFmpegFrame Frame { get; }

    /*
     * 重采样上下文：负责把解码输出统一转换成目标 PCM 格式。
     */
    public FFmpegSwrContext ResampleContext { get; }

    /*
     * 当前被选中的目标音频流索引。
     * 后续读包时要用它过滤掉视频包、字幕包和其他无关流。
     */
    public int AudioStreamIndex { get; }

    /*
     * 对外统一暴露的输出格式描述。
     */
    public AudioDecoderOutputFormat OutputFormat { get; }

    /*
     * 释放顺序必须和依赖关系相反：
     * 重采样器 -> 帧 -> 包 -> 解码器 -> 容器。
     *
     * 这样可以避免上层对象还在引用下层资源时就把下层提前释放掉。
     */
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;

        ResampleContext.Dispose();
        Frame.Dispose();
        Packet.Dispose();
        CodecContext.Dispose();
        FormatContext.Dispose();
    }
}
