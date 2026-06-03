using FFmpeg.AutoGen;
using SDL2;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

/// <summary>
/// 音频输出引擎：管理 SDL 设备、解码器和音频回调。
///
/// 职责：
/// 1. 打开/关闭 SDL 音频输出设备。
/// 2. 持有 AudioDecoder 实例，持续解码 PCM 数据。
/// 3. 管理 <see cref="AudioBuffer"/> 作为解码器和 SDL 回调之间的桥梁。
/// 4. 管理 SDL 音频子系统的进程级生命周期。
///
/// 这是底层实现，不包含"已停止不可重启"等策略——这些由 <see cref="AudioOutput"/> 负责。
/// </summary>
internal sealed partial class AudioOutputCore : IDisposable
{
    // SDL 音频子系统初始化是进程级共享状态，需要全局锁保护引用计数。
    private static readonly object SdlAudioInitLock = new();

    // 当前进程内有多少个 AudioOutputCore 正在持有 SDL 音频子系统。
    private static int sdlAudioReferenceCount;

    // 标记 SDL 音频子系统是否由当前类负责初始化。
    private static bool sdlAudioOwned;

    // 保护实例级状态：disposed 标记和 SDL 设备操作。
    private readonly object stateLock = new();

    // 负责从文件中解码 PCM 数据的解码器。
    private readonly AudioDecoder decoder;

    // SDL 返回的音频设备 ID。
    private readonly uint deviceId;

    // 当前输出格式描述。
    private readonly AudioDecoderOutputFormat outputFormat;

    // 每次最少读取多少字节，对齐到采样帧边界。
    private readonly int minReadBytes;

    // 目标缓冲字节数：希望托管缓冲区大致维持在这个水位附近。
    private readonly int targetBufferedBytes;

    // 必须把回调委托保存在字段里，避免被 GC 回收。
    private readonly SDL.SDL_AudioCallback audioCallback;

    // 线程安全的环形缓冲区：解码器写入，SDL 回调读出。
    private AudioBuffer buffer;

    // Dispose 幂等标记。
    private bool disposed;

    /// <summary>
    /// 构造音频输出引擎：打开 SDL 设备，创建解码器和缓冲区。
    /// </summary>
    internal AudioOutputCore(
        string filepath,
        int preferredSampleRate,
        int preferredChannels,
        AVSampleFormat outputSampleFormat,
        ushort deviceBufferFrames,
        int targetBufferMilliseconds,
        string? ffmpegRootPath,
        string? deviceName)
    {
        // 将 FFmpeg 的采样格式映射到 SDL 可识别的格式常量。
        var sdlSampleFormat = GetSdlAudioFormat(outputSampleFormat);

        // 计算"一个声道的一个采样点"占多少字节。
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSampleFormat));

        // 确保 SDL 音频子系统已经就绪。
        RetainSdlAudioSubsystem();

        // 绑定实例方法作为 SDL 回调入口。
        audioCallback = OnAudioCallback;

        // 先用局部变量持有原生资源，只有全部成功后再转移给字段，保证构造异常安全。
        uint createdDeviceId = 0;
        AudioDecoder? createdDecoder = null;

        try
        {
            // 告诉 SDL：我们希望设备使用什么输出参数。
            var desiredSpec = new SDL.SDL_AudioSpec
            {
                freq = preferredSampleRate,
                format = sdlSampleFormat,
                channels = (byte)preferredChannels,
                samples = deviceBufferFrames,
                callback = audioCallback,
                userdata = IntPtr.Zero,
            };

            // 打开输出设备。
            createdDeviceId = SDL.SDL_OpenAudioDevice(deviceName!, 0, ref desiredSpec, out var obtainedSpec, 0);
            if (createdDeviceId == 0)
                throw CreateSdlException("open audio output device");

            // 让解码器直接输出成"设备期望的格式"，避免播放线程再做额外转换。
            createdDecoder = new AudioDecoder(
                filepath,
                desiredSpec.freq,
                desiredSpec.channels,
                outputSampleFormat,
                deviceBufferFrames,
                ffmpegRootPath);

            // 构造到这里说明关键资源都创建成功了，把所有权正式转交给字段。
            decoder = createdDecoder;
            deviceId = createdDeviceId;

            // 记录输出格式给调用方查询，也供内部缓冲计算使用。
            outputFormat = new AudioDecoderOutputFormat(
                desiredSpec.freq,
                desiredSpec.channels,
                outputSampleFormat,
                bytesPerSample);

            // 最少读取字节数对齐到完整采样帧边界。
            minReadBytes = AlignToBlock(Math.Max(outputFormat.BlockAlign, checked((int)obtainedSpec.samples * outputFormat.BlockAlign)));

            // 目标缓冲字节数取"最少读取量"和"按目标毫秒换算出的缓存量"的较大者。
            targetBufferedBytes = AlignToBlock(Math.Max(minReadBytes, CalculateBufferedBytes(outputFormat, targetBufferMilliseconds)));

            // 用目标值初始化环形缓冲区，避免频繁扩容。
            buffer = new AudioBuffer(targetBufferedBytes);
        }
        catch
        {
            createdDecoder?.Dispose();
            if (createdDeviceId != 0)
                SDL.SDL_CloseAudioDevice(createdDeviceId);
            ReleaseSdlAudioSubsystem();
            throw;
        }
    }

    /// <summary>
    /// 输出格式信息。
    /// </summary>
    internal AudioDecoderOutputFormat OutputFormat => outputFormat;

    /// <summary>
    /// 底层解码器是否已经到达文件末尾。
    /// </summary>
    internal bool IsEndOfStream => decoder.IsEndOfStream;

    /// <summary>
    /// 当前托管缓冲区中是否还有尚未被 SDL 消费的音频数据。
    /// </summary>
    internal bool HasBufferedAudio
    {
        get
        {
            ThrowIfDisposed();
            return buffer.HasData;
        }
    }

    /// <summary>
    /// 启动 SDL 设备（取消暂停）。
    /// </summary>
    internal void Start()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            SDL.SDL_PauseAudioDevice(deviceId, 0);
        }
    }

    /// <summary>
    /// 暂停 SDL 设备。
    /// </summary>
    internal void Pause()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }
    }

    /// <summary>
    /// 清空缓冲区并暂停设备。供 <see cref="AudioOutput.Stop"/> 调用。
    /// </summary>
    internal void DrainAndPause()
    {
        lock (stateLock)
        {
            if (disposed)
                return;

            buffer.Clear();
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }
    }

    /// <summary>
    /// 执行一次"补帧"操作：如果托管缓冲低于目标水位，则从解码器拉取数据。
    /// </summary>
    /// <returns>true 表示后续仍可能继续播放；false 表示解码结束且缓冲也已耗尽。</returns>
    internal bool PumpOnce()
    {
        ThrowIfDisposed();

        // 先读取当前缓存量。
        var bufferedBytes = buffer.Length;

        // 如果缓存已达到目标水位，本次无需继续解码。
        if (bufferedBytes >= targetBufferedBytes)
            return true;

        // 如果解码器已经 EOF，那么接下来是否还能播，只取决于缓存是否还剩数据。
        if (decoder.IsEndOfStream)
            return buffer.HasData;

        // 本次希望从解码器读取多少字节。
        var bytesToRead = AlignToBlock(Math.Max(minReadBytes, targetBufferedBytes - bufferedBytes));

        // 向解码器拉取 PCM 数据。
        var chunk = decoder.ReadBytes(bytesToRead);

        // 读到了有效数据才追加进托管缓冲。
        if (chunk.Length > 0)
            buffer.Append(chunk.Buffer, chunk.Offset, chunk.Length);

        // 如果本次读完还没 EOF，说明之后还能继续补帧；
        // 即使已 EOF，只要缓冲区还有数据，也仍然算"还能播"。
        return !chunk.IsEndOfStream || buffer.HasData;
    }

    /// <summary>
    /// 释放 SDL 设备、解码器和本地缓冲。
    /// </summary>
    public void Dispose()
    {
        if (disposed)
            return;

        lock (stateLock)
        {
            if (disposed)
                return;

            disposed = true;

            // 先暂停设备，防止回调线程继续进入。
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }

        // 关闭 SDL 设备。
        SDL.SDL_CloseAudioDevice(deviceId);

        // 释放底层 FFmpeg 解码器资源。
        decoder.Dispose();

        // 归还对 SDL 音频子系统的持有。
        ReleaseSdlAudioSubsystem();

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// 若对象已释放则抛出异常。
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioOutputCore));
    }

    // ══════════════════════════════════════════════
    // 缓冲辅助方法
    // ══════════════════════════════════════════════

    /// <summary>
    /// 将"目标缓存毫秒数"换算为字节数。
    /// </summary>
    private static int CalculateBufferedBytes(AudioDecoderOutputFormat format, int milliseconds)
    {
        // 先用 long 计算，避免中间乘法在 int 范围内溢出。
        var bytes = (long)format.SampleRate * format.BlockAlign * milliseconds / 1000;

        // 至少保证返回一个 block，避免出现 0 或半帧的无效结果。
        return checked((int)Math.Max(format.BlockAlign, bytes));
    }

    /// <summary>
    /// 将任意字节数向上对齐到完整采样帧边界。
    /// </summary>
    private int AlignToBlock(int value)
    {
        var remainder = value % outputFormat.BlockAlign;
        if (remainder == 0)
            return value;
        return checked(value + outputFormat.BlockAlign - remainder);
    }

    /// <summary>
    /// SDL 音频线程回调：从缓冲区拉取数据写入原生输出流。
    /// </summary>
    private void OnAudioCallback(IntPtr userdata, IntPtr stream, int len)
    {
        if (len <= 0)
            return;

        buffer.FillStream(stream, len);
    }
}
