using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.FFmpeg;

public static unsafe class FFmpegFileInfo
{
    public static PcmFormat GetFileInfo(string filepath)
    {
        AVFormatContext* formatCtx = null;
        try
        {
            FFmpegError.ThrowIfError(
                ffmpeg.avformat_open_input(&formatCtx, filepath, null, null),
                $"open audio source <{filepath}>");

            FFmpegError.ThrowIfError(
                ffmpeg.avformat_find_stream_info(formatCtx, null),
                $"find stream info <{filepath}>");

            var streamIndex = ffmpeg.av_find_best_stream(
                formatCtx,
                AVMediaType.AVMEDIA_TYPE_AUDIO,
                -1,
                -1,
                null,
                0);

            if (streamIndex < 0)
                throw new InvalidOperationException("No audio stream.");

            var codecpar = formatCtx->streams[streamIndex]->codecpar;

            return new PcmFormat(
                SampleRate: codecpar->sample_rate,
                Channels: codecpar->ch_layout.nb_channels,
                SampleFormat: FFmpegPcmMapper.ToPcmSampleFormat((AVSampleFormat)codecpar->format)
            );
        }
        catch
        {
            // TODO
            // try
            // {
            //     ffmpeg.avformat_close_input(&formatCtx);
            // }
            // catch (Exception exception)
            // {
            //     Console.WriteLine(exception);
            // }
            ffmpeg.avformat_close_input(&formatCtx);
            throw;
        }
    }
}
