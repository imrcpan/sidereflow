using SDL2;
using SidereFlow.Playback.Audio;
using SidereFlow.Playback.Decode;

namespace SidereFlow.Playback.Output;

internal static class AudioSdlUtils
{
    public static ushort FromPcmSampleFormat(PcmSampleFormat format)
    {
        return format switch
        {
            PcmSampleFormat.U8 => SDL.AUDIO_U8,
            PcmSampleFormat.S16 => SDL.AUDIO_S16SYS,
            PcmSampleFormat.S32 => SDL.AUDIO_S32SYS,
            PcmSampleFormat.F32 => SDL.AUDIO_F32SYS,
            _ => throw new NotSupportedException(
                $"PCM sample format <{format}> is not supported."),
        };
    }

    public static PcmSampleFormat ToPcmSampleFormat(ushort format)
    {
        return format switch
        {
            _ when format == SDL.AUDIO_U8 => PcmSampleFormat.U8,
            _ when format == SDL.AUDIO_S16SYS => PcmSampleFormat.S16,
            _ when format == SDL.AUDIO_S32SYS => PcmSampleFormat.S32,
            _ when format == SDL.AUDIO_F32SYS => PcmSampleFormat.F32,
            _ => throw new NotSupportedException(
                $"SDL audio format <{format}> is not supported."),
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
