using SDL2;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal static class SdlAudioInterop
{
    public static ushort GetSdlAudioFormat(PcmSampleFormat sampleFormat)
    {
        return sampleFormat switch
        {
            PcmSampleFormat.U8 => SDL.AUDIO_U8,
            PcmSampleFormat.S16 => SDL.AUDIO_S16SYS,
            PcmSampleFormat.S32 => SDL.AUDIO_S32SYS,
            PcmSampleFormat.F32 => SDL.AUDIO_F32SYS,
            _ => throw new NotSupportedException($"PCM sample format '{sampleFormat}' is not supported by SDL2-CS audio output."),
        };
    }

    public static PcmSampleFormat GetPcmSampleFormat(ushort sdlAudioFormat)
    {
        return sdlAudioFormat switch
        {
            var value when value == SDL.AUDIO_U8 => PcmSampleFormat.U8,
            var value when value == SDL.AUDIO_S16SYS => PcmSampleFormat.S16,
            var value when value == SDL.AUDIO_S32SYS => PcmSampleFormat.S32,
            var value when value == SDL.AUDIO_F32SYS => PcmSampleFormat.F32,
            _ => throw new NotSupportedException($"SDL audio format '{sdlAudioFormat}' is not supported by PcmFormat mapping."),
        };
    }

    public static InvalidOperationException CreateSdlException(string action)
    {
        var message = SDL.SDL_GetError();
        if (string.IsNullOrWhiteSpace(message))
            message = "Unknown SDL2 error.";

        return new InvalidOperationException($"Failed to {action}: {message}");
    }
}
