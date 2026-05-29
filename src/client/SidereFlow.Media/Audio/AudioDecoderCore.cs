using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Audio;

/// <summary>
/// 音频解码核心引擎（internal，由 AudioDecoderExample2 或其他公开 API 包装使用）。
///
/// 职责：将任意格式的音频文件解码并重采样为指定 PCM 格式，通过 ReadInto 以"拉模型"对外输出。
///
/// 内部封装了完整的 FFmpeg 推-拉解码循环（send-packet → receive-frame → resample），
/// 并将解码器异步的 EAGAIN/EOF 语义转换为调用方可同步拉取的 Span&lt;byte&gt; 接口。
/// </summary>
internal sealed unsafe class AudioDecoderCore : IDisposable
{
    // ═══════════════════════════════════════════════════════════════
    // FFmpeg 原生资源包装字段（构造时一次性创建，Dispose 时统一释放）
    // ═══════════════════════════════════════════════════════════════

    // 容器上下文：打开媒体文件、读取流信息、从文件中逐个读取压缩包（av_read_frame）
    private readonly FFmpegFormatContext formatContext;

    // 解码器上下文：持有解码器实例，负责 send_packet（送入压缩包）和 receive_frame（取出原始帧）
    private readonly FFmpegCodecContext codecContext;

    // 压缩数据包：复用的 AVPacket 实例，每次 av_read_frame 覆盖写入
    // 复用避免每帧分配新对象，这是 FFmpeg 的标准用法
    private readonly FFmpegPacket packet;

    // 原始音频帧：复用的 AVFrame 实例，每次 avcodec_receive_frame 覆盖写入
    private readonly FFmpegFrame frame;

    // 重采样器：将解码后的音频从源格式（文件中的采样率/声道/格式）转换为目标格式
    private readonly FFmpegSwrContext resampleContext;

    // 文件中音频流的索引（stream_index），用于在 av_read_frame 时过滤非目标流（如视频、字幕）
    private readonly int audioStreamIndex;

    // ═══════════════════════════════════════════════════════════════
    // 状态字段 —— 驱动解码循环的有限状态机
    // ═══════════════════════════════════════════════════════════════

    // 已解码但尚未被调用方取走的 PCM 数据缓冲区。
    // 解码器每次产出的数据量不一定等于调用方请求的量，多余的部分暂存于此。
    // 置为 Array.Empty 表示"已耗尽，可以丢弃引用让 GC 回收"。
    private byte[] pendingBuffer = Array.Empty<byte>();

    // 下一次 CopyFromPending 在 pendingBuffer 中的读取起始位置
    private int pendingOffset;

    // pendingBuffer 中有效数据的长度（字节数）
    private int pendingLength;

    // 文件中的所有压缩包是否已全部读取并送入解码器。
    // 当 av_read_frame 返回 AVERROR_EOF 时置为 true。
    private bool inputExhausted;

    // 是否已向解码器发送过冲刷信号（null packet）。
    // FFmpeg 解码器有内部缓冲帧（如 MP3 的 primming padding），
    // 需要在输入耗尽后发送 null 包来冲刷出这些延迟帧。
    private bool flushPacketSent;

    // 流是否已彻底结束：文件读完 + 解码器排空 + 重采样器排空。
    // 此时不会再有新数据产出，ReadInto 将返回 0。
    private bool endOfStream;

    // Dispose 幂等标记
    private bool disposed;

    /// <summary>
    /// 构造解码引擎，打开文件并初始化完整的 FFmpeg 解码管线。
    ///
    /// 采用"临时变量 + 所有权转移"模式：先用局部变量逐步创建各 FFmpeg 包装对象，
    /// 全部创建成功后再一次性赋值给 readonly 字段。若中途失败，
    /// catch 块负责清理已创建的部分，保证不会出现半初始化状态。
    /// </summary>
    /// <param name="filepath">音频文件路径</param>
    /// <param name="outputSampleRate">目标采样率（Hz），如 48000</param>
    /// <param name="outputChannels">目标声道数，1=单声道，2=立体声</param>
    /// <param name="outputSampleFormat">目标采样格式，如 AV_SAMPLE_FMT_S16（16 位有符号整数）</param>
    /// <param name="ffmpegRootPath">FFmpeg 原生动态库所在目录，null 则使用系统默认搜索路径</param>
    public AudioDecoderCore(
        string filepath,
        int outputSampleRate,
        int outputChannels,
        AVSampleFormat outputSampleFormat,
        string? ffmpegRootPath)
    {
        // ── 参数校验 ──
        // 只有调用方无法合理检查的边界才在此处校验；
        // 其余检查（如文件是否存在）由下游 FFmpeg API 在打开时自然失败

        if (string.IsNullOrWhiteSpace(filepath))
            throw new ArgumentException("File path cannot be empty.", nameof(filepath));
        if (outputSampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSampleRate));
        if (outputChannels <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputChannels));

        // ── 设置 FFmpeg 原生库路径（进程内全局，通常在首次构造时设置）──
        if (!string.IsNullOrWhiteSpace(ffmpegRootPath))
            ffmpeg.RootPath = ffmpegRootPath;

        // ── 验证输出采样格式是否被 FFmpeg 支持 ──
        // av_get_bytes_per_sample 返回每个采样点的字节数；返回 <= 0 表示不支持的格式
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new InvalidOperationException($"Unsupported output sample format: {outputSampleFormat}.");

        // ── 临时变量：用于逐步构建，全部成功后再转移所有权给 readonly 字段 ──
        FFmpegFormatContext? createdFormatContext = null;
        FFmpegCodecContext? createdCodecContext = null;
        FFmpegPacket? createdPacket = null;
        FFmpegFrame? createdFrame = null;
        FFmpegSwrContext? createdResampleContext = null;

        try
        {
            // ── 步骤1: 打开文件并读取流信息 ──
            // avformat_open_input 自动检测容器格式（MP3/WAV/AAC/MP4 等）
            // avformat_find_stream_info 扫描文件以获取每条流的编码参数
            createdFormatContext = new FFmpegFormatContext(filepath);

            // ── 步骤2: 找到最佳音频流并获取解码器指针 ──
            // av_find_best_stream 让 FFmpeg 自动选择文件中质量最好的音频流
            var selectedAudioStreamIndex = createdFormatContext.FindBestAudioStream(out var codec);
            FfmpegError.ThrowIfError(
                selectedAudioStreamIndex,
                $"find audio stream for '{filepath}'");

            // 理论上 FindBestAudioStream 返回 >= 0 时 codec 不应为 null，但防御性检查
            if (codec == null)
                throw new InvalidOperationException($"No decoder found for '{filepath}'.");

            // ── 步骤3: 创建并配置解码器上下文 ──
            var audioStream = createdFormatContext.GetStream(selectedAudioStreamIndex);
            createdCodecContext = new FFmpegCodecContext(codec);               // avcodec_alloc_context3
            createdCodecContext.ApplyCodecParameters(audioStream->codecpar);   // avcodec_parameters_to_context
            createdCodecContext.EnsureAudioChannelLayout(audioStream->codecpar); // 补全可能缺失的声道布局
            createdCodecContext.Open(codec);                                   // avcodec_open2

            // ── 步骤4: 创建复用的包和帧对象 ──
            // packet 和 frame 在整个解码生命周期中复用同一实例，每次调用覆盖写入
            createdPacket = new FFmpegPacket();   // av_packet_alloc
            createdFrame = new FFmpegFrame();     // av_frame_alloc

            // ── 步骤5: 创建重采样器 ──
            // 连接源格式（解码器输出）和目标格式（调用方期望），内部会初始化 SwrContext
            createdResampleContext = new FFmpegSwrContext(
                createdCodecContext,
                outputSampleRate,
                outputChannels,
                outputSampleFormat);

            // ── 全部成功：一次性将临时变量的所有权转移给 readonly 字段 ──
            formatContext = createdFormatContext;
            codecContext = createdCodecContext;
            packet = createdPacket;
            frame = createdFrame;
            resampleContext = createdResampleContext;
            audioStreamIndex = selectedAudioStreamIndex;

            // ── 暴露输出格式供调用方查询（分配读缓冲区大小、对齐计算等）──
            OutputFormat = new AudioDecoderOutputFormat(
                outputSampleRate,
                outputChannels,
                outputSampleFormat,
                bytesPerSample);
        }
        catch
        {
            // ── 构造中途失败：手动释放所有已创建的原生资源 ──
            // 注意：不能依赖 Dispose()，因为 C# 的 Dispose 只在构造成功后才生效。
            // 释放顺序为逆序（后依赖先释放）。
            createdResampleContext?.Dispose();
            createdFrame?.Dispose();
            createdPacket?.Dispose();
            createdCodecContext?.Dispose();
            createdFormatContext?.Dispose();
            throw;  // 原异常继续向上传播
        }
    }

    /// <summary>
    /// 解码输出的 PCM 格式描述（采样率、声道数、采样格式、单采样字节数）。
    /// 调用方据此分配读取缓冲区和进行 BlockAlign 对齐计算。
    /// </summary>
    public AudioDecoderOutputFormat OutputFormat { get; }

    /// <summary>
    /// 流是否已彻底结束。endOfStream 为 true 且 pendingBuffer 已全部被消费。
    /// 此时继续调用 ReadInto 将始终返回 0。
    /// </summary>
    public bool IsEndOfStream => endOfStream && PendingBytes == 0;

    /// <summary>
    /// 从解码引擎拉取 PCM 数据，填入 destination。
    ///
    /// 语义：
    /// - "尽力而为"填充，实际填充量通过返回值告知（可能小于 destination.Length）
    /// - 返回 0 表示当前无更多数据可用：如果 IsEndOfStream 为 true 则流已结束；
    ///   否则只是暂时无数据（解码器需要更多输入），调用方可稍后重试
    /// - destination.Length 必须为 BlockAlign 的整数倍，保证每次读取的都是完整采样帧
    /// </summary>
    /// <param name="destination">目标缓冲区，长度必须为 BlockAlign 的整数倍</param>
    /// <returns>实际填入的字节数</returns>
    public int ReadInto(Span<byte> destination)
    {
        ThrowIfDisposed();

        // 空目标：直接返回 0，不做任何操作
        if (destination.Length == 0)
            return 0;

        // 对齐校验：PCM 数据以"采样帧"（一个时间点 × 所有声道）为单位，
        // 半个采样帧的数据无法被音频设备消费
        if (destination.Length % OutputFormat.BlockAlign != 0)
            throw new ArgumentException(
                $"Destination length must align with block size {OutputFormat.BlockAlign}.",
                nameof(destination));

        var totalWritten = 0;

        // ── 循环填充，直到目标缓冲区满或数据源耗尽 ──
        while (totalWritten < destination.Length)
        {
            // 优先从 pendingBuffer 中拷贝（上次解码未消费完的剩余数据）
            totalWritten += CopyFromPending(destination[totalWritten..]);
            if (totalWritten >= destination.Length)
                break;   // 已满足请求量，无需触发新解码

            // pending 不够用，触发一次解码循环
            if (!TryDecodeNextChunk())
                break;   // 解码引擎已耗尽，无更多数据
        }

        return totalWritten;
    }

    /// <summary>
    /// 释放所有 FFmpeg 原生资源。
    /// 释放顺序为逆序：重采样器 → 帧 → 包 → 解码器 → 容器。
    /// 顺序不能乱——如果先释放容器而 packet 后续还引用它，会导致 use-after-free。
    /// 多次调用安全（幂等）。
    /// </summary>
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;

        // 清空 pending 状态，释放对托管 byte[] 的引用
        pendingBuffer = Array.Empty<byte>();
        pendingOffset = 0;
        pendingLength = 0;

        // 按依赖关系的逆序释放 FFmpeg 资源
        resampleContext.Dispose();   // swr_free(&swr)
        frame.Dispose();             // av_frame_free(&frame)
        packet.Dispose();            // av_packet_free(&packet)
        codecContext.Dispose();      // avcodec_free_context(&codec_ctx)
        formatContext.Dispose();     // avformat_close_input(&fmt_ctx)

        // 抑制终结器：资源已显式释放，不需要 GC 再次触发 Finalize
        GC.SuppressFinalize(this);
    }

    // ═══════════════════════════════════════════════════════════════
    // 私有方法
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// pendingBuffer 中尚未被取走的有效字节数。
    /// </summary>
    private int PendingBytes => pendingLength - pendingOffset;

    /// <summary>
    /// 将 pendingBuffer 中尚未被消费的数据拷贝到 destination。
    /// 如果 pending 数据全部被消费则重置 pendingBuffer 为空数组（释放引用）。
    /// </summary>
    /// <returns>实际拷贝的字节数</returns>
    private int CopyFromPending(Span<byte> destination)
    {
        // 无 pending 数据，直接返回
        if (PendingBytes <= 0)
            return 0;

        // 拷贝量为 min(目标容量, pending 剩余量)
        var bytesToCopy = Math.Min(destination.Length, PendingBytes);
        pendingBuffer.AsSpan(pendingOffset, bytesToCopy).CopyTo(destination);
        pendingOffset += bytesToCopy;

        // pending 数据全部被消费 → 复位，释放对 byte[] 的引用以便 GC 回收
        if (pendingOffset >= pendingLength)
        {
            pendingBuffer = Array.Empty<byte>();
            pendingOffset = 0;
            pendingLength = 0;
        }

        return bytesToCopy;
    }

    /// <summary>
    /// 解码引擎的核心状态机：从解码器拉取下一帧，重采样后写入 pendingBuffer。
    ///
    /// 实现了 FFmpeg 推-拉模型的完整错误处理路径：
    ///   receiveResult >= 0   → 成功获取一帧 → 重采样 → 写 pending
    ///   receiveResult == EOF → 解码器排空   → 冲刷重采样器 → 标记 endOfStream
    ///   receiveResult == EAGAIN → 需要更多输入 → 尝试读包送入解码器
    ///   receiveResult < 0 且非上 → 不可恢复错误 → 抛异常
    /// </summary>
    /// <returns>true 表示有新数据写入 pendingBuffer，false 表示流已彻底耗尽</returns>
    private bool TryDecodeNextChunk()
    {
        while (true)
        {
            // ── 尝试从解码器取出一个已解码的原始音频帧 ──
            // 对应 ffmpeg.avcodec_receive_frame(codecCtx, frame)
            var receiveResult = codecContext.ReceiveFrame(frame);

            // ═══ 路径1：成功接收到一帧 ═══
            if (receiveResult >= 0)
            {
                try
                {
                    // 将解码帧重采样为目标格式，结果写入 pendingBuffer
                    pendingBuffer = resampleContext.Convert(frame);
                    pendingOffset = 0;
                    pendingLength = pendingBuffer.Length;
                }
                finally
                {
                    // ★ 关键：无论重采样是否成功，都必须释放帧的内部缓冲区引用。
                    // avcodec_receive_frame 会给 frame 内部 buffer 增加引用计数，
                    // 不调 av_frame_unref 会导致原生内存泄漏。
                    // 放在 finally 中确保即使 Convert 抛异常也会执行。
                    frame.Unref();   // av_frame_unref
                }

                // 重采样后产生了有效数据 → 通知调用方
                if (pendingLength > 0)
                    return true;

                // 重采样后为空（罕见情况，如编码器输出零长度帧）→ 继续尝试
                continue;
            }

            // ═══ 路径2：解码器已排空（EOF）═══
            // avcodec_receive_frame 返回 AVERROR_EOF 表示解码器内部缓冲区已空，
            // 且不会再产出新帧。但重采样器（SwrContext）可能还有滤波延迟采样。
            if (FfmpegError.IsEndOfFile(receiveResult))
            {
                // 冲刷重采样器：以 null 输入调用 swr_convert 使其输出内部缓冲的剩余采样
                pendingBuffer = resampleContext.Drain();
                pendingOffset = 0;
                pendingLength = pendingBuffer.Length;

                // 冲刷出最后的数据
                if (pendingLength > 0)
                    return true;

                // 重采样器也排空了 → 整个流彻底结束
                endOfStream = true;
                return false;
            }

            // ═══ 路径3：非 EAGAIN 且非 EOF 的错误 → 不可恢复，直接抛异常 ═══
            if (!FfmpegError.IsAgain(receiveResult))
                FfmpegError.ThrowIfError(receiveResult, "receive decoded audio frame");

            // ═══ 路径4：EAGAIN —— 解码器需要更多输入数据才能继续产出帧 ═══
            // 这不是错误，而是 FFmpeg 推-拉模型的正常状态：
            // 解码器需要新的 packet 才能继续解码。

            // 4a. 文件还有未读取的 packet → 尝试从文件中读包并送入解码器
            if (!inputExhausted)
            {
                if (TryReadAndSendPacket())
                    continue;   // 成功送入了一个包，回到循环开头再尝试接收帧

                // TryReadAndSendPacket 返回 false → 文件已读完（av_read_frame 返回 EOF）
                inputExhausted = true;
            }

            // 4b. 文件已读完，但还没向解码器发送过冲刷信号
            // 向解码器发送 null packet → 解码器会输出内部缓冲的剩余帧（延迟帧）
            // 这对 MP3/AAC 等有帧重叠的编码器至关重要：不冲刷会丢失流末尾的音频数据
            if (!flushPacketSent)
            {
                FfmpegError.ThrowIfError(
                    codecContext.SendPacket(null),   // null = flush signal
                    "flush audio decoder");
                flushPacketSent = true;
                continue;   // 回到循环开头尝试接收冲刷出的帧
            }

            // 4c. 文件读完 + 已发送过 flush → 再次冲刷重采样器获取最后的数据
            // （此时解码器可能已在上述步骤中产出最后帧，重采样器需 final drain）
            pendingBuffer = resampleContext.Drain();
            pendingOffset = 0;
            pendingLength = pendingBuffer.Length;

            if (pendingLength > 0)
                return true;

            // 重采样器也彻底空了 → 流结束
            endOfStream = true;
            return false;
        }
    }

    /// <summary>
    /// 从文件中读取下一个压缩包，过滤非音频流，送入解码器。
    ///
    /// 调用约定：无论返回什么，packet 的 Unref 都会在 finally 中执行。
    ///
    /// FFmpeg 的 av_read_frame 为每个 packet 在内部分配缓冲区，
    /// 必须配对 av_packet_unref 释放，否则造成原生内存泄漏。
    /// </summary>
    /// <returns>
    /// true 表示成功将一个音频包送入了编解码器（或解码器返回 EAGAIN 暂时无法接收）；
    /// false 表示文件已读完（AVERROR_EOF）
    /// </returns>
    private bool TryReadAndSendPacket()
    {
        while (true)
        {
            // ── 从容器文件读取一个压缩包 ──
            // av_read_frame 返回文件中"下一个"包，按存储顺序，不区分流类型。
            // 在包含视频+音频的媒体文件中，此调用也可能返回视频/字幕包。
            var readResult = formatContext.ReadFrame(packet);

            // 文件读取出错或 EOF
            if (readResult < 0)
            {
                // EOF：文件中的包已全部读完
                if (FfmpegError.IsEndOfFile(readResult))
                {
                    // 即使 EOF 也需要 Unref：最后一个未完成的包可能已分配了内部缓冲区
                    packet.Unref();
                    return false;
                }

                // 非 EOF 错误：不可恢复
                FfmpegError.ThrowIfError(readResult, "read next audio packet");
            }

            try
            {
                // ── 流过滤 ──
                // 跳过非目标音频流的包（如视频流、字幕流、其他音轨），
                // 只将属于目标流的音频包送入解码器
                if (packet.pointer->stream_index != audioStreamIndex)
                    continue;   // 跳过此包，继续读下一个

                // ── 将音频包送入解码器 ──
                var sendResult = codecContext.SendPacket(packet);

                // 解码器内部输入缓冲区已满，暂时无法接收更多包。
                // 此时应回到上层去消费输出（receive_frame），腾出空间后再重试发送。
                // 返回 true 告诉 TryDecodeNextChunk "我读取并尝试了送入操作"，
                // 由上层继续驱动解码循环。
                if (FfmpegError.IsAgain(sendResult))
                    return true;

                // 正常送入成功，或其他非 EAGAIN 错误
                FfmpegError.ThrowIfError(sendResult, "submit audio packet to decoder");
                return true;
            }
            finally
            {
                // ★ 关键：无论上述分支走哪条路径（跳过非音频流、SendPacket 成功/失败/异常），
                // 都必须释放 av_read_frame 为本次 packet 分配的内部缓冲区。
                // 放在 finally 中保证不会因 continue 或异常而泄漏。
                packet.Unref();   // av_packet_unref
            }
        }
    }

    /// <summary>
    /// 检查是否已释放，若是则抛出 ObjectDisposedException。
    /// 每个公开方法在访问原生资源前都需调用此检查。
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioDecoderCore));
    }
}
