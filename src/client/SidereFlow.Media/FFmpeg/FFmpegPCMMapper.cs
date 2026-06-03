using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.FFmpeg;

internal static class FFmpegPCMMapper
{
    public static PCMSampleFormat ToPCMSampleFormat(AVSampleFormat sampleFormat)
    {
        if (ffmpeg.av_sample_fmt_is_planar(sampleFormat) != 0)
            throw new NotSupportedException($"Planar FFmpeg sample format '{sampleFormat}' is not supported by PCM mapping.");

        return sampleFormat switch
        {
            AVSampleFormat.AV_SAMPLE_FMT_U8 => PCMSampleFormat.U8,
            AVSampleFormat.AV_SAMPLE_FMT_S16 => PCMSampleFormat.S16,
            AVSampleFormat.AV_SAMPLE_FMT_S32 => PCMSampleFormat.S32,
            AVSampleFormat.AV_SAMPLE_FMT_FLT => PCMSampleFormat.F32,
            AVSampleFormat.AV_SAMPLE_FMT_DBL => PCMSampleFormat.F64,
            _ => throw new NotSupportedException($"FFmpeg sample format '{sampleFormat}' is not supported by PCM mapping."),
        };
    }

    public static AVSampleFormat ToAVSampleFormat(PCMSampleFormat sampleFormat)
    {
        return sampleFormat switch
        {
            PCMSampleFormat.U8 => AVSampleFormat.AV_SAMPLE_FMT_U8,
            PCMSampleFormat.S16 => AVSampleFormat.AV_SAMPLE_FMT_S16,
            PCMSampleFormat.S32 => AVSampleFormat.AV_SAMPLE_FMT_S32,
            PCMSampleFormat.F32 => AVSampleFormat.AV_SAMPLE_FMT_FLT,
            PCMSampleFormat.F64 => AVSampleFormat.AV_SAMPLE_FMT_DBL,
            _ => throw new NotSupportedException($"PCM sample format '{sampleFormat}' is not supported by FFmpeg mapping."),
        };
    }
}
