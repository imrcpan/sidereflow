using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using SDL2;

namespace SidereFlow.Media.Audio;

/// <summary>
/// 基于 SDL2-CS 的音频输出器。
///
/// 这条输出链路的职责是：
/// 1. 使用 <see cref="AudioDecoder"/> 从媒体文件中持续解码 PCM 数据。
/// 2. 将解码后的字节流暂存在托管缓冲区 <c>bufferedAudio</c> 中。
/// 3. 由 SDL 的音频回调线程按需拉取数据，写入原生音频设备缓冲区。
/// 4. 当当前没有足够音频数据时，用静音数据补齐，避免设备读到未初始化内容。
///
/// 注意：这里使用的是 SDL2-CS 2.0.0 提供的 callback 模式，
/// 而不是 SDL 的 queued audio 模式，因为该版本包装未暴露 <c>SDL_QueueAudio</c>。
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
    private const int DefaultTargetQueueMilliseconds = 120;

    // PlayToEnd 轮询补帧时的默认休眠时间，避免空转占满 CPU。
    private const int DefaultPollMilliseconds = 8;

    // SDL 音频子系统初始化是进程级共享状态，因此这里需要全局锁保护引用计数。
    private static readonly object SdlAudioInitLock = new();

    // 当前进程内有多少个 AudioOutput 正在持有 SDL 音频子系统。
    private static int sdlAudioReferenceCount;

    // 标记 SDL 音频子系统是否由当前类负责初始化。
    // 如果是别人先初始化的，我们销毁时就不应擅自关闭。
    private static bool sdlAudioOwned;

    // 保护实例级状态：托管缓冲区、停止标记、Dispose 标记等。
    private readonly object stateLock = new();

    // 负责从文件中解码 PCM 数据的解码器。
    private readonly AudioDecoder decoder;

    // SDL 返回的音频设备 ID，后续 Start/Pause/Close 都依赖它。
    private readonly uint deviceId;

    // 当前输出格式描述：采样率、声道数、采样格式、每采样字节数。
    private readonly AudioDecoderOutputFormat outputFormat;

    // 每次最少读取多少字节，以避免一次只拉很小块数据导致频繁调度。
    private readonly int minReadBytes;

    // 目标缓冲字节数：希望托管缓冲区大致维持在这个量附近。
    private readonly int targetBufferedBytes;

    // 必须把回调委托保存在字段里，避免被 GC 回收后 SDL 仍持有悬空函数指针。
    private readonly SDL.SDL_AudioCallback audioCallback;

    // 托管端音频缓存区，保存已经解码但还没被 SDL 消费的 PCM 数据。
    private byte[] bufferedAudio = [];

    // 当前有效数据在 bufferedAudio 中的起始偏移。
    private int bufferedOffset;

    // 当前有效数据长度（字节数）。
    private int bufferedLength;

    // 静音缓冲区：当 SDL 回调请求的数据量大于当前可用音频量时，用它补零。
    private byte[] silenceBuffer = [];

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
        int targetQueueMilliseconds = DefaultTargetQueueMilliseconds,
        string? ffmpegRootPath = null,
        string? deviceName = null)
    {
        // 文件路径不能为空，否则连最基本的打开媒体文件都无法进行。
        if (string.IsNullOrWhiteSpace(filepath))
            throw new ArgumentException("File path cannot be empty.", nameof(filepath));

        // 采样率必须大于 0。
        if (preferredSampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(preferredSampleRate));

        // SDL 的 channels 字段是 byte，因此这里同时约束上界不能超过 255。
        if (preferredChannels <= 0 || preferredChannels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(preferredChannels));

        // 设备缓冲帧数不能为 0，否则 SDL 无法建立合理的回调缓冲。
        if (deviceBufferFrames == 0)
            throw new ArgumentOutOfRangeException(nameof(deviceBufferFrames));

        // 目标缓冲时长必须大于 0，避免后续计算出无意义的缓冲目标。
        if (targetQueueMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetQueueMilliseconds));

        // 将 FFmpeg 的采样格式映射到 SDL 可识别的格式常量。
        var sdlSampleFormat = GetSdlAudioFormat(outputSampleFormat);

        // 计算“一个声道的一个采样点”占多少字节，例如 S16 = 2，F32 = 4。
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSampleFormat));

        // 在真正打开设备前，先确保 SDL 音频子系统已经就绪。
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
                // 希望的采样率。
                freq = preferredSampleRate,

                // 希望的采样格式。
                format = sdlSampleFormat,

                // 希望的声道数。
                channels = (byte)preferredChannels,

                // 每次回调大致以多少帧为单位取数据。
                samples = deviceBufferFrames,

                // SDL 会在音频线程中回调此委托以索取 PCM 数据。
                callback = audioCallback,

                // 这里没有额外 userdata 需要传给回调，因此设为零指针。
                userdata = IntPtr.Zero,
            };

            // 打开输出设备。
            // 注意：SDL2-CS 的签名把 device 写成了非空 string，
            // 这里用 null-forgiving 仅用于通过可空分析；运行时仍允许传 null 表示默认设备。
            createdDeviceId = SDL.SDL_OpenAudioDevice(deviceName!, 0, ref desiredSpec, out var obtainedSpec, 0);
            if (createdDeviceId == 0)
                throw CreateSdlException("open audio output device");

            // 让解码器直接输出成“设备期望的格式”，避免播放线程再做额外转换。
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

            // 最少读取字节数取“一个 block”与“一个设备回调块”的较大者，
            // 再对齐到完整采样帧边界。
            minReadBytes = AlignToBlock(Math.Max(outputFormat.BlockAlign, checked((int)obtainedSpec.samples * outputFormat.BlockAlign)));

            // 目标缓冲字节数取“最少读取量”和“按目标毫秒换算出的缓存量”的较大者，
            // 同样对齐到 block 边界。
            targetBufferedBytes = AlignToBlock(Math.Max(minReadBytes, CalculateBufferedBytes(outputFormat, targetQueueMilliseconds)));
        }
        catch
        {
            // 如果解码器已创建，构造失败时需要立即释放，避免泄漏。
            createdDecoder?.Dispose();

            // 如果设备已打开，同样要立刻关闭。
            if (createdDeviceId != 0)
                SDL.SDL_CloseAudioDevice(createdDeviceId);

            // 归还 SDL 音频子系统引用。
            ReleaseSdlAudioSubsystem();
            throw;
        }
    }

    /// <summary>
    /// 输出格式信息，供上层了解 SDL/解码器最终采用的 PCM 规格。
    /// </summary>
    public AudioDecoderOutputFormat OutputFormat => outputFormat;

    /// <summary>
    /// 底层解码器是否已经彻底到达文件末尾。
    /// </summary>
    public bool IsEndOfStream => decoder.IsEndOfStream;

    /// <summary>
    /// 当前托管缓冲区中是否还有尚未被 SDL 消费的音频数据。
    /// </summary>
    public bool HasBufferedAudio
    {
        get
        {
            // 读取缓冲状态时需要加锁，避免与音频回调线程并发修改冲突。
            lock (stateLock)
            {
                ThrowIfDisposed();
                return bufferedLength > 0;
            }
        }
    }

    /// <summary>
    /// 开始播放：让 SDL 从暂停状态切换为运行状态。
    /// </summary>
    public void Start()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();

            // 0 表示取消暂停，SDL 会开始周期性触发音频回调。
            SDL.SDL_PauseAudioDevice(deviceId, 0);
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

            // 1 表示暂停设备。
            SDL.SDL_PauseAudioDevice(deviceId, 1);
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

            // 清空本地缓存状态。
            bufferedOffset = 0;
            bufferedLength = 0;

            // 同时暂停 SDL 设备，防止音频线程继续拉取数据。
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }
    }

    /// <summary>
    /// 执行一次“补帧”操作：如果托管缓冲低于目标水位，则继续从解码器拉取数据。
    /// </summary>
    /// <returns>
    /// true 表示后续仍可能继续播放；
    /// false 表示解码结束且缓冲也已耗尽。
    /// </returns>
    public bool PumpOnce()
    {
        ThrowIfDisposed();
        ThrowIfStopped();

        int bufferedBytes;
        lock (stateLock)
        {
            // 先读取当前缓存量。
            bufferedBytes = bufferedLength;

            // 如果缓存已达到目标水位，本次无需继续解码。
            if (bufferedBytes >= targetBufferedBytes)
                return true;
        }

        // 如果解码器已经 EOF，那么接下来是否还能播，只取决于缓存是否还剩数据。
        if (decoder.IsEndOfStream)
        {
            lock (stateLock)
                return bufferedLength > 0;
        }

        // 本次希望从解码器读取多少字节：至少读一个最小块，
        // 也尽量把缓冲补到目标值，并确保按 block 对齐。
        var bytesToRead = AlignToBlock(Math.Max(minReadBytes, targetBufferedBytes - bufferedBytes));

        // 向解码器拉取 PCM 数据。
        var chunk = decoder.ReadBytes(bytesToRead);

        // 读到了有效数据才追加进托管缓冲。
        if (chunk.Length > 0)
            AppendChunk(chunk.Buffer, chunk.Offset, chunk.Length);

        // 如果本次读完还没 EOF，说明之后还能继续补帧；
        // 即使已 EOF，只要缓冲区还有数据，也仍然算“还能播”。
        lock (stateLock)
            return !chunk.IsEndOfStream || bufferedLength > 0;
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
        // 第一层快速幂等判断。
        if (disposed)
            return;

        lock (stateLock)
        {
            // 第二层加锁后再次判断，避免多线程重复释放。
            if (disposed)
                return;

            disposed = true;
            stopped = true;

            // 主动断开对大数组的引用，帮助 GC 后续回收。
            bufferedAudio = [];
            bufferedOffset = 0;
            bufferedLength = 0;
            silenceBuffer = [];

            // 先暂停设备，防止回调线程继续进入。
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }

        // 关闭 SDL 设备。
        SDL.SDL_CloseAudioDevice(deviceId);

        // 释放底层 FFmpeg 解码器资源。
        decoder.Dispose();

        // 归还对 SDL 音频子系统的持有。
        ReleaseSdlAudioSubsystem();

        // 标准 Dispose 模式：告知 GC 不需要再为此对象运行终结逻辑。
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

        if (channels <= 0)
            throw new ArgumentOutOfRangeException(nameof(channels));

        if (channels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(channels));

        // 从 FFmpeg 获取采样字节数。
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(sampleFormat);
        if (bytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleFormat));

        // 额外验证一次该格式是否可被 SDL 接受。
        _ = GetSdlAudioFormat(sampleFormat);

        // 返回描述对象，不创建任何设备实例。
        return new AudioDecoderOutputFormat(sampleRate, channels, sampleFormat, bytesPerSample);
    }

    /// <summary>
    /// 将“目标缓存毫秒数”换算为字节数。
    /// 公式：采样率 × 每帧字节数 × 秒数。
    /// </summary>
    private static int CalculateBufferedBytes(AudioDecoderOutputFormat format, int milliseconds)
    {
        // 先用 long 计算，避免中间乘法在 int 范围内溢出。
        var bytes = (long)format.SampleRate * format.BlockAlign * milliseconds / 1000;

        // 至少保证返回一个 block，避免出现 0 或半帧的无效结果。
        return checked((int)Math.Max(format.BlockAlign, bytes));
    }

    /// <summary>
    /// 将 FFmpeg 采样格式映射为 SDL 的音频格式常量。
    /// </summary>
    private static ushort GetSdlAudioFormat(AVSampleFormat sampleFormat)
    {
        // SDL 这里按交错格式（interleaved）输出，
        // 不直接接受 planar 数据，因此平面格式直接拒绝。
        if (ffmpeg.av_sample_fmt_is_planar(sampleFormat) != 0)
            throw new NotSupportedException($"Planar audio format '{sampleFormat}' is not supported by SDL2-CS audio output.");

        // 将常见 PCM 格式映射到 SDL 对应常量。
        return sampleFormat switch
        {
            AVSampleFormat.AV_SAMPLE_FMT_U8 => SDL.AUDIO_U8,
            AVSampleFormat.AV_SAMPLE_FMT_S16 => SDL.AUDIO_S16SYS,
            AVSampleFormat.AV_SAMPLE_FMT_S32 => SDL.AUDIO_S32SYS,
            AVSampleFormat.AV_SAMPLE_FMT_FLT => SDL.AUDIO_F32SYS,
            _ => throw new NotSupportedException($"Audio format '{sampleFormat}' is not supported by SDL2-CS audio output."),
        };
    }

    /// <summary>
    /// 将任意字节数向上对齐到完整采样帧边界。
    /// </summary>
    private int AlignToBlock(int value)
    {
        // 计算当前值距离下一个 block 边界差多少。
        var remainder = value % outputFormat.BlockAlign;

        // 本来就对齐好了则直接返回。
        if (remainder == 0)
            return value;

        // 否则向上补齐，确保不会截断半个采样帧。
        return checked(value + outputFormat.BlockAlign - remainder);
    }

    /// <summary>
    /// 将解码得到的 PCM 数据追加到托管缓冲尾部。
    /// </summary>
    private void AppendChunk(byte[] source, int offset, int length)
    {
        // 空块无需处理。
        if (length <= 0)
            return;

        lock (stateLock)
        {
            // 确保尾部有足够空间容纳本次新增数据。
            EnsureBufferCapacity(length);

            // 把新的 PCM 字节拷贝到当前有效区尾部。
            source.AsSpan(offset, length).CopyTo(bufferedAudio.AsSpan(bufferedOffset + bufferedLength, length));

            // 更新有效长度。
            bufferedLength += length;
        }
    }

    /// <summary>
    /// 确保托管缓冲至少还能再写入 additionalBytes 个字节。
    /// </summary>
    private void EnsureBufferCapacity(int additionalBytes)
    {
        // 计算扩容后至少需要的有效容量。
        var requiredBytes = checked(bufferedLength + additionalBytes);

        // 计算当前尾部连续空闲容量。
        var tailCapacity = bufferedAudio.Length - (bufferedOffset + bufferedLength);

        // 如果尾部空间已足够，直接返回。
        if (tailCapacity >= additionalBytes)
            return;

        // 如果整块数组总容量够，只是前面有已消费空间，
        // 那么把有效数据搬到开头即可复用原数组。
        if (requiredBytes <= bufferedAudio.Length)
        {
            if (bufferedLength > 0)
                Buffer.BlockCopy(bufferedAudio, bufferedOffset, bufferedAudio, 0, bufferedLength);

            bufferedOffset = 0;
            return;
        }

        // 如果总容量也不够，就重新分配更大的数组。
        // 策略：新容量至少能容纳 requiredBytes，
        // 同时尽量按“翻倍”或“目标缓冲值”取较大者，减少频繁扩容。
        var newCapacity = bufferedAudio.Length == 0
            ? Math.Max(requiredBytes, targetBufferedBytes)
            : Math.Max(requiredBytes, Math.Max(bufferedAudio.Length * 2, targetBufferedBytes));

        // 分配新数组。
        var newBuffer = new byte[newCapacity];

        // 把现有有效数据搬过去。
        if (bufferedLength > 0)
            Buffer.BlockCopy(bufferedAudio, bufferedOffset, newBuffer, 0, bufferedLength);

        // 切换到新数组，并把有效区重置到从 0 开始。
        bufferedAudio = newBuffer;
        bufferedOffset = 0;
    }

    /// <summary>
    /// 确保静音缓冲至少有 requiredBytes 大小。
    /// </summary>
    private void EnsureSilenceCapacity(int requiredBytes)
    {
        // 够大就不必重复分配。
        if (requiredBytes <= silenceBuffer.Length)
            return;

        // 新数组默认全 0，正好可作为静音 PCM。
        silenceBuffer = new byte[requiredBytes];
    }

    /// <summary>
    /// SDL 音频线程回调：把托管缓冲中的 PCM 写入 SDL 提供的原生输出缓冲区。
    /// </summary>
    private void OnAudioCallback(IntPtr userdata, IntPtr stream, int len)
    {
        // SDL 没请求数据时无需处理。
        if (len <= 0)
            return;

        lock (stateLock)
        {
            // 如果对象已停止或已释放，不再输出真实数据，直接补静音。
            if (disposed || stopped)
            {
                EnsureSilenceCapacity(len);
                Marshal.Copy(silenceBuffer, 0, stream, len);
                return;
            }

            // 记录本次实际写入了多少字节。
            var copiedBytes = 0;

            // 只要本地缓冲里还有数据，就先尽可能拷贝过去。
            if (bufferedLength > 0)
            {
                // 本次最多只能写 len 字节，也不能超过当前缓冲量。
                copiedBytes = Math.Min(len, bufferedLength);

                // 从托管数组复制到 SDL 传入的原生输出缓冲区。
                Marshal.Copy(bufferedAudio, bufferedOffset, stream, copiedBytes);

                // 前移读取游标。
                bufferedOffset += copiedBytes;

                // 减少剩余有效字节数。
                bufferedLength -= copiedBytes;

                // 如果这次恰好把缓存吃空，则把 offset 复位为 0，
                // 方便下次从数组开头重新利用空间。
                if (bufferedLength == 0)
                    bufferedOffset = 0;
            }

            // 计算还缺多少字节。
            var remainingBytes = len - copiedBytes;

            // 如果已经完全填满，本次回调结束。
            if (remainingBytes <= 0)
                return;

            // 缓冲数据不足时，用静音补齐剩余部分，避免爆音/脏数据。
            EnsureSilenceCapacity(remainingBytes);
            Marshal.Copy(silenceBuffer, 0, IntPtr.Add(stream, copiedBytes), remainingBytes);
        }
    }

    /// <summary>
    /// 将 SDL 最近一次错误转换为托管异常。
    /// </summary>
    private static InvalidOperationException CreateSdlException(string action)
    {
        // 读取 SDL 的线程本地错误字符串。
        var message = SDL.SDL_GetError();

        // 某些情况下 SDL 可能没给出具体文本，兜底一个通用消息。
        if (string.IsNullOrWhiteSpace(message))
            message = "Unknown SDL2 error.";

        return new InvalidOperationException($"Failed to {action}: {message}");
    }

    /// <summary>
    /// 增加对 SDL 音频子系统的持有引用，并在首次使用时完成初始化。
    /// </summary>
    private static void RetainSdlAudioSubsystem()
    {
        lock (SdlAudioInitLock)
        {
            // 只有第一个实例需要负责检查/初始化 SDL 音频子系统。
            if (sdlAudioReferenceCount == 0)
            {
                // 查询当前进程里 SDL 音频子系统是否已经初始化。
                var alreadyInitialized = (SDL.SDL_WasInit(SDL.SDL_INIT_AUDIO) & SDL.SDL_INIT_AUDIO) != 0;
                if (!alreadyInitialized)
                {
                    // 如果还没初始化，就由当前类负责初始化它。
                    var result = SDL.SDL_InitSubSystem(SDL.SDL_INIT_AUDIO);
                    if (result != 0)
                        throw CreateSdlException("initialize SDL audio subsystem");

                    sdlAudioOwned = true;
                }
                else
                {
                    // 如果是外部初始化的，我们只借用，不负责关闭。
                    sdlAudioOwned = false;
                }
            }

            // 增加引用计数。
            sdlAudioReferenceCount++;
        }
    }

    /// <summary>
    /// 释放对 SDL 音频子系统的持有引用；当最后一个实例释放时，必要时关闭子系统。
    /// </summary>
    private static void ReleaseSdlAudioSubsystem()
    {
        lock (SdlAudioInitLock)
        {
            // 防御式判断，避免异常路径导致重复归还时出现负计数。
            if (sdlAudioReferenceCount == 0)
                return;

            // 先减计数。
            sdlAudioReferenceCount--;

            // 只有当没有实例再使用它，并且它确实是我们初始化的，才真正关闭。
            if (sdlAudioReferenceCount == 0 && sdlAudioOwned)
            {
                SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);
                sdlAudioOwned = false;
            }
        }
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
