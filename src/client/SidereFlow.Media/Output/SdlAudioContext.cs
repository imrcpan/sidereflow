using FFmpeg.AutoGen;
using SDL2;

namespace SidereFlow.Media.Output;

/// <summary>
/// Process-level SDL audio subsystem lifecycle with reference counting.
/// </summary>
internal sealed class SdlAudioContext : IDisposable
{
    private static readonly Lock InitLock = new();
    private static int refCount;
    private static bool owned;

    private SdlAudioContext() { }

    public static SdlAudioContext Acquire()
    {
        lock (InitLock)
        {
            if (refCount == 0)
            {
                var alreadyInit = (SDL.SDL_WasInit(SDL.SDL_INIT_AUDIO) & SDL.SDL_INIT_AUDIO) != 0;
                if (!alreadyInit)
                {
                    var result = SDL.SDL_InitSubSystem(SDL.SDL_INIT_AUDIO);
                    if (result != 0)
                        throw CreateSdlException("initialize SDL audio subsystem");
                    owned = true;
                }
                else
                {
                    owned = false;
                }
            }
            refCount++;
        }
        return new SdlAudioContext();
    }

    public void Dispose()
    {
        lock (InitLock)
        {
            if (refCount == 0)
                return;
            refCount--;
            if (refCount == 0 && owned)
            {
                SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);
                owned = false;
            }
        }
    }

    public static ushort GetSdlAudioFormat(AVSampleFormat sampleFormat)
    {
        if (ffmpeg.av_sample_fmt_is_planar(sampleFormat) != 0)
            throw new NotSupportedException($"Planar audio format '{sampleFormat}' is not supported by SDL2-CS audio output.");

        return sampleFormat switch
        {
            AVSampleFormat.AV_SAMPLE_FMT_U8 => SDL.AUDIO_U8,
            AVSampleFormat.AV_SAMPLE_FMT_S16 => SDL.AUDIO_S16SYS,
            AVSampleFormat.AV_SAMPLE_FMT_S32 => SDL.AUDIO_S32SYS,
            AVSampleFormat.AV_SAMPLE_FMT_FLT => SDL.AUDIO_F32SYS,
            _ => throw new NotSupportedException($"Audio format '{sampleFormat}' is not supported by SDL2-CS audio output."),
        };
    }

    internal static InvalidOperationException CreateSdlException(string action)
    {
        var message = SDL.SDL_GetError();
        if (string.IsNullOrWhiteSpace(message))
            message = "Unknown SDL2 error.";
        return new InvalidOperationException($"Failed to {action}: {message}");
    }
}
