using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.FFmpeg;

internal static class FFmpegPcmMapper
{
    public static PcmSampleFormat ToPcmSampleFormat(AVSampleFormat sampleFormat)
    {
        if (ffmpeg.av_sample_fmt_is_planar(sampleFormat) != 0)
            throw new NotSupportedException($"Planar FFmpeg sample format '{sampleFormat}' is not supported by PcmFormat mapping.");

        return sampleFormat switch
        {
            AVSampleFormat.AV_SAMPLE_FMT_U8 => PcmSampleFormat.U8,
            AVSampleFormat.AV_SAMPLE_FMT_S16 => PcmSampleFormat.S16,
            AVSampleFormat.AV_SAMPLE_FMT_S32 => PcmSampleFormat.S32,
            AVSampleFormat.AV_SAMPLE_FMT_FLT => PcmSampleFormat.F32,
            AVSampleFormat.AV_SAMPLE_FMT_DBL => PcmSampleFormat.F64,
            _ => throw new NotSupportedException($"FFmpeg sample format '{sampleFormat}' is not supported by PcmFormat mapping."),
        };
    }

    public static AVSampleFormat ToAVSampleFormat(PcmSampleFormat sampleFormat)
    {
        return sampleFormat switch
        {
            PcmSampleFormat.U8 => AVSampleFormat.AV_SAMPLE_FMT_U8,
            PcmSampleFormat.S16 => AVSampleFormat.AV_SAMPLE_FMT_S16,
            PcmSampleFormat.S32 => AVSampleFormat.AV_SAMPLE_FMT_S32,
            PcmSampleFormat.F32 => AVSampleFormat.AV_SAMPLE_FMT_FLT,
            PcmSampleFormat.F64 => AVSampleFormat.AV_SAMPLE_FMT_DBL,
            _ => throw new NotSupportedException($"PCM sample format '{sampleFormat}' is not supported by FFmpeg mapping."),
        };
    }
}
