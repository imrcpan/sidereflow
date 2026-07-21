using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Tests.FFmpeg;

public sealed class FFmpegErrorPureTests
{
    [Fact]
    public void ThrowIfError_WithSuccess_DoesNotThrow()
    {
        FFmpegError.ThrowIfError(0);
    }

    [Fact]
    public void ErrorHelpers_RecognizeKnownCodes()
    {
        Assert.True(FFmpegError.IsEndOfFile(ffmpeg.AVERROR_EOF));
        Assert.True(FFmpegError.IsEAGAIN(ffmpeg.AVERROR(ffmpeg.EAGAIN)));
        Assert.False(FFmpegError.IsEndOfFile(0));
        Assert.False(FFmpegError.IsEAGAIN(0));
    }

    [Fact]
    public void FfmpegException_PreservesErrorCode()
    {
        var exception = new FFmpegException(1234, "sample");

        Assert.Equal(1234, exception.ErrorCode);
        Assert.Equal("sample", exception.Message);
    }
}

[Collection(FFmpegNativeCollection.Name)]
public sealed class FFmpegErrorNativeTests
{
    public FFmpegErrorNativeTests(FFmpegTestContext _) { }
    [Fact]
    public void ThrowIfError_WithFailure_ThrowsFfmpegException()
    {
        var exception = Assert.Throws<FFmpegException>(
            () => FFmpegError.ThrowIfError(ffmpeg.AVERROR_EOF, "flush decoder"));

        Assert.Equal(ffmpeg.AVERROR_EOF, exception.ErrorCode);
        Assert.Contains("flush decoder", exception.Message);
    }

    [Fact]
    public void GetErrorMessage_ForKnownCode_ReturnsText()
    {
        var message = FFmpegError.GetErrorMessage(ffmpeg.AVERROR_EOF);

        Assert.False(string.IsNullOrWhiteSpace(message));
    }
}
