using FFmpeg.AutoGen;
using SDL2;

namespace SidereFlow.Media.Output;

internal static class SdlAudioInterop
{
    public static int GetBytesPerSample(AVSampleFormat sampleFormat)
    {
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(sampleFormat);
        if (bytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleFormat));

        return bytesPerSample;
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

    public static AVSampleFormat GetAvSampleFormat(ushort sdlAudioFormat)
    {
        return sdlAudioFormat switch
        {
            var value when value == SDL.AUDIO_U8 => AVSampleFormat.AV_SAMPLE_FMT_U8,
            var value when value == SDL.AUDIO_S16SYS => AVSampleFormat.AV_SAMPLE_FMT_S16,
            var value when value == SDL.AUDIO_S32SYS => AVSampleFormat.AV_SAMPLE_FMT_S32,
            var value when value == SDL.AUDIO_F32SYS => AVSampleFormat.AV_SAMPLE_FMT_FLT,
            _ => throw new NotSupportedException($"SDL audio format '{sdlAudioFormat}' is not supported by FFmpeg audio output mapping."),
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
