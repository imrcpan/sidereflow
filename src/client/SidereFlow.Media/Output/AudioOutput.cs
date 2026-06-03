using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

/// <summary>
/// 基于 SDL2-CS 的音频输出器。
///
/// 这条输出链路的职责是：
/// 1. 使用 <see cref="AudioDecoder"/> 从媒体文件中持续解码 PCM 数据。
/// 2. 将解码后的字节流暂存在托管缓冲区中。
/// 3. 由 SDL 的音频回调线程按需拉取数据，写入原生音频设备缓冲区。
/// 4. 当当前没有足够音频数据时，用静音数据补齐，避免设备读到未初始化内容。
///
/// 该类为策略层，负责"已停止即不可重启"等生命周期约束；
/// 底层引擎逻辑委托给 <see cref="AudioOutputCore"/>。
/// </summary>
internal sealed class AudioOutput : IDisposable
{
    // 默认输出采样率：48kHz，是桌面音频里常见且兼容性较好的值。
    private const int DefaultPreferredSampleRate = 48000;

    // 默认输出声道数：2 声道，即立体声。
    private const int DefaultPreferredChannels = 2;

    // 默认设备缓冲帧数：SDL 会据此申请底层设备缓冲。
    private const ushort DefaultDeviceBufferFrames = 4096;

    // 目标托管缓冲时长（毫秒）：用于决定我们希望在本地预先缓存多少音频。
    private const int DefaultTargetBufferMilliseconds = 120;

    // PlayToEnd 轮询补帧时的默认休眠时间，避免空转占满 CPU。
    private const int DefaultPollMilliseconds = 8;

    // 保护实例级状态：stopped、disposed 标记。
    private readonly object stateLock = new();

    // 底层音频输出引擎。
    private readonly AudioOutputCore core;

    // 一旦 Stop 被调用，实例不再允许继续播放。
    private bool stopped;

    // Dispose 幂等标记。
    private bool disposed;

    /// <summary>
    /// 构造音频输出器：打开 SDL 音频设备，并创建与设备格式匹配的解码器。
    /// </summary>
    public AudioOutput(
        string filepath,
        int preferredSampleRate = DefaultPreferredSampleRate,
        int preferredChannels = DefaultPreferredChannels,
        AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,
        ushort deviceBufferFrames = DefaultDeviceBufferFrames,
        int targetBufferMilliseconds = DefaultTargetBufferMilliseconds,
        string? ffmpegRootPath = null,
        string? deviceName = null)
    {
        // 文件路径不能为空。
        if (string.IsNullOrWhiteSpace(filepath))
            throw new ArgumentException("File path cannot be empty.", nameof(filepath));

        // 采样率必须大于 0。
        if (preferredSampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(preferredSampleRate));

        // SDL 的 channels 字段是 byte，因此同时约束上界不能超过 255。
        if (preferredChannels <= 0 || preferredChannels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(preferredChannels));

        // 设备缓冲帧数不能为 0。
        if (deviceBufferFrames == 0)
            throw new ArgumentOutOfRangeException(nameof(deviceBufferFrames));

        // 目标缓冲时长必须大于 0。
        if (targetBufferMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetBufferMilliseconds));

        core = new AudioOutputCore(
            filepath,
            preferredSampleRate,
            preferredChannels,
            outputSampleFormat,
            deviceBufferFrames,
            targetBufferMilliseconds,
            ffmpegRootPath,
            deviceName);
    }

    /// <summary>
    /// 输出格式信息，供上层了解 SDL/解码器最终采用的 PCM 规格。
    /// </summary>
    public AudioDecoderOutputFormat OutputFormat => core.OutputFormat;

    /// <summary>
    /// 底层解码器是否已经彻底到达文件末尾。
    /// </summary>
    public bool IsEndOfStream => core.IsEndOfStream;

    /// <summary>
    /// 当前托管缓冲区中是否还有尚未被 SDL 消费的音频数据。
    /// </summary>
    public bool HasBufferedAudio => core.HasBufferedAudio;

    /// <summary>
    /// 开始播放：让 SDL 从暂停状态切换为运行状态。
    /// </summary>
    public void Start()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();
            core.Start();
        }
    }

    /// <summary>
    /// 暂停播放：SDL 设备不再继续触发音频回调。
    /// </summary>
    public void Pause()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            core.Pause();
        }
    }

    /// <summary>
    /// 停止播放并清空托管缓冲。
    /// 停止后此实例不再允许重新启动。
    /// </summary>
    public void Stop()
    {
        lock (stateLock)
        {
            // 已释放或已停止时直接返回，保持幂等。
            if (disposed || stopped)
                return;

            // 标记停止后，后续任何播放入口都会抛异常。
            stopped = true;
        }

        // 清空引擎缓冲并暂停设备。
        core.DrainAndPause();
    }

    /// <summary>
    /// 执行一次"补帧"操作：如果托管缓冲低于目标水位，则继续从解码器拉取数据。
    /// </summary>
    /// <returns>
    /// true 表示后续仍可能继续播放；
    /// false 表示解码结束且缓冲也已耗尽。
    /// </returns>
    public bool PumpOnce()
    {
        ThrowIfDisposed();
        ThrowIfStopped();
        return core.PumpOnce();
    }

    /// <summary>
    /// 同步播放到流末尾。
    /// 该方法会循环补帧，直到解码结束且缓冲耗尽。
    /// </summary>
    public void PlayToEnd(CancellationToken cancellationToken = default)
    {
        // 开始前先取消 SDL 设备暂停状态。
        Start();

        try
        {
            while (true)
            {
                // 支持外部取消，便于上层中断播放。
                cancellationToken.ThrowIfCancellationRequested();

                // 补一次帧。
                var hasMoreData = PumpOnce();

                // 解码结束且缓冲已空时退出循环。
                if (!hasMoreData)
                    break;

                // 适当休眠，避免持续轮询导致 CPU 空转。
                Thread.Sleep(DefaultPollMilliseconds);
            }
        }
        catch
        {
            // 如果播放循环异常退出，先暂停设备，避免 SDL 继续拉取旧状态数据。
            Pause();
            throw;
        }
    }

    /// <summary>
    /// 在线程池上异步执行 <see cref="PlayToEnd"/>。
    /// </summary>
    public Task PlayToEndAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ThrowIfStopped();
        return Task.Run(() => PlayToEnd(cancellationToken), cancellationToken);
    }

    /// <summary>
    /// 释放 SDL 设备、解码器和本地缓冲。
    /// </summary>
    public void Dispose()
    {
        lock (stateLock)
        {
            if (disposed)
                return;

            disposed = true;
            stopped = true;
        }

        core.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// 生成一份默认输出格式描述，供上层在构造前做配置协商。
    /// </summary>
    public static AudioDecoderOutputFormat GetPreferredFormat(
        int sampleRate = DefaultPreferredSampleRate,
        int channels = DefaultPreferredChannels,
        AVSampleFormat sampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16)
    {
        // 基本参数校验。
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (channels <= 0 || channels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(channels));

        // 从 FFmpeg 获取采样字节数。
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(sampleFormat);
        if (bytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleFormat));

        // 额外验证一次该格式是否可被 SDL 接受。
        _ = AudioOutputCore.GetSdlAudioFormat(sampleFormat);

        // 返回描述对象，不创建任何设备实例。
        return new AudioDecoderOutputFormat(sampleRate, channels, sampleFormat, bytesPerSample);
    }

    /// <summary>
    /// 若对象已释放则抛出异常。
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioOutput));
    }

    /// <summary>
    /// 若对象已停止则抛出异常。
    /// </summary>
    private void ThrowIfStopped()
    {
        if (stopped)
            throw new InvalidOperationException("Audio output has already been stopped.");
    }
}
