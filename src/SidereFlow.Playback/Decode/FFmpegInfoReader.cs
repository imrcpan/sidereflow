using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

internal static unsafe class FFmpegInfoReader
{
    public static byte[]? ReadCover(string path)
    {
        AVFormatContext* formatContext = null;
        try
        {
            FFmpegError.ThrowIfError(
                ffmpeg.avformat_open_input(
                    &formatContext,
                    path,
                    null,
                    null),
                "Failed to open media file.");
            FFmpegError.ThrowIfError(
                ffmpeg.avformat_find_stream_info(
                    formatContext,
                    null),
                "Failed to read stream info.");
            for (var i = 0; i < formatContext->nb_streams; i++)
            {
                var stream = formatContext->streams[i];
                if ((stream->disposition & ffmpeg.AV_DISPOSITION_ATTACHED_PIC) == 0)
                    continue;
                var packet = stream->attached_pic;
                if (packet.data == null || packet.size <= 0)
                    return null;
                var buffer = new byte[packet.size];
                Marshal.Copy(
                    (IntPtr)packet.data,
                    buffer,
                    0,
                    packet.size);
                return buffer;
            }
            return null;
        }
        finally
        {
            if (formatContext != null)
                ffmpeg.avformat_close_input(&formatContext);
        }
    }
}
