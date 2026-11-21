using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Playback.Decode;

internal static unsafe class FFmpegError
{
    public static Logger Logger { get; } = Logger.GetDefault();

    public static void ThrowIfError(int errorCode, string? action = null)
    {
        if (errorCode >= 0)
            return;
        var message = GetErrorMessage(errorCode);
        if (!string.IsNullOrWhiteSpace(action))
            message = $"FFmpeg failed to {action}: {message}";
        Logger.Error($"FFmpeg ErrorCode {errorCode}: {message}");
        throw new FFmpegException(errorCode, message);
    }

    public static bool IsEndOfFile(int errorCode)
    {
        return errorCode == ffmpeg.AVERROR_EOF;
    }

    public static bool IsEAGAIN(int errorCode)
    {
        return errorCode == ffmpeg.AVERROR(ffmpeg.EAGAIN);
    }

    public static string GetErrorMessage(int errorCode)
    {
        Span<byte> buffer = stackalloc byte[1024];
        fixed (byte* bufferPtr = buffer)
        {
            var result = ffmpeg.av_strerror(
                errorCode,
                bufferPtr,
                (ulong)buffer.Length);
            if (result < 0)
                return $"Unknown FFmpeg error ({errorCode}).";
            return Marshal.PtrToStringAnsi((nint)bufferPtr)
                   ?? $"Unknown FFmpeg error ({errorCode}).";
        }
    }
}
