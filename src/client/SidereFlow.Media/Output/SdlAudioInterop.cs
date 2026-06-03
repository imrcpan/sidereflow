using SDL2;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal static class SdlAudioInterop
{
    public static ushort GetSdlAudioFormat(PCMSampleFormat sampleFormat)
    {
        return sampleFormat switch
        {
            PCMSampleFormat.U8 => SDL.AUDIO_U8,
            PCMSampleFormat.S16 => SDL.AUDIO_S16SYS,
            PCMSampleFormat.S32 => SDL.AUDIO_S32SYS,
            PCMSampleFormat.F32 => SDL.AUDIO_F32SYS,
            _ => throw new NotSupportedException($"PCM sample format '{sampleFormat}' is not supported by SDL2-CS audio output."),
        };
    }

    public static PCMSampleFormat GetPCMSampleFormat(ushort sdlAudioFormat)
    {
        return sdlAudioFormat switch
        {
            var value when value == SDL.AUDIO_U8 => PCMSampleFormat.U8,
            var value when value == SDL.AUDIO_S16SYS => PCMSampleFormat.S16,
            var value when value == SDL.AUDIO_S32SYS => PCMSampleFormat.S32,
            var value when value == SDL.AUDIO_F32SYS => PCMSampleFormat.F32,
            _ => throw new NotSupportedException($"SDL audio format '{sdlAudioFormat}' is not supported by PCM mapping."),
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
