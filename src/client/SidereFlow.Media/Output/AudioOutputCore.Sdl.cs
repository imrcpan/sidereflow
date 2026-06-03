using FFmpeg.AutoGen;
using SDL2;

namespace SidereFlow.Media.Output;

internal sealed partial class AudioOutputCore
{
    /// <summary>
    /// 将 FFmpeg 采样格式映射为 SDL 的音频格式常量。
    /// </summary>
    internal static ushort GetSdlAudioFormat(AVSampleFormat sampleFormat)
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
}
