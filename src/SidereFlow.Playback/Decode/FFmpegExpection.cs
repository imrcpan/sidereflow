namespace SidereFlow.Playback.Decode;

public sealed class FFmpegException : Exception
{
    public int ErrorCode { get; }

    public FFmpegException(string message)
        : base(message)
    {
    }

    public FFmpegException(int errorCode, string message)
        : base(message)
    {
        ErrorCode = errorCode;
    }

    public FFmpegException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public FFmpegException(
        int errorCode,
        string message,
        Exception innerException)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }
}