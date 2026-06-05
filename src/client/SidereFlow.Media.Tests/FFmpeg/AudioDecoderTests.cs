using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Tests.FFmpeg;

[Collection(FFmpegNativeCollection.Name)]
public sealed class AudioDecoderTests
{
    private readonly FFmpegTestContext context;

    public AudioDecoderTests(FFmpegTestContext context)
    {
        this.context = context;
    }

    [Fact]
    public void Constructor_WithNonPositiveInitialFrames_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AudioDecoder(context.Mono16kWavePath, initBufferFrames: 0));
    }

    [Fact]
    public void ReadFrames_WithNonPositiveCount_Throws()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);
        Assert.Throws<ArgumentOutOfRangeException>(() => decoder.ReadFrames(0));
    }

    [Fact]
    public void ReadBytes_WithMisalignedSize_Throws()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);
        Assert.Throws<ArgumentException>(() => decoder.ReadBytes(decoder.OutputFormat.BlockAlign - 1));
    }

    [Fact]
    public void ReadFrames_AfterDispose_Throws()
    {
        var decoder = new AudioDecoder(context.Mono16kWavePath);
        decoder.Dispose();
        Assert.Throws<ObjectDisposedException>(() => decoder.ReadFrames(1));
    }

    [Fact]
    public void ReadFrames_ReturnsDataWithCorrectAlignment()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);
        var chunk = decoder.ReadFrames(256);

        Assert.True(chunk.Length > 0);
        Assert.Equal(0, chunk.Length % decoder.OutputFormat.BlockAlign);
    }

    [Fact]
    public void ReadFrames_ReusesInternalBuffer()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);
        var first = decoder.ReadFrames(256);
        var second = decoder.ReadFrames(256);

        Assert.Same(first.Buffer, second.Buffer);
    }

    [Fact]
    public void ReadBytes_WithNonPositiveSize_Throws()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);
        Assert.Throws<ArgumentOutOfRangeException>(() => decoder.ReadBytes(0));
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var decoder = new AudioDecoder(context.Mono16kWavePath);
        decoder.Dispose();
        decoder.Dispose();
    }

    [Fact]
    public void ReadBytes_AfterEndOfStream_ReturnsEndOfStream()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);
        while (!decoder.IsEndOfStream)
            decoder.ReadFrames(512);

        var chunk = decoder.ReadBytes(decoder.OutputFormat.BlockAlign);

        Assert.True(chunk.IsEndOfStream);
        Assert.Equal(0, chunk.Length);
    }

    [Fact]
    public void ReadFrames_BufferGrowsWhenRequestExceedsInitialSize()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath, initBufferFrames: 1);
        var chunk = decoder.ReadFrames(1024);
        Assert.True(chunk.Length > 0);
    }

    [Fact]
    public void ReadFrames_DrainesToEndOfStream()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);
        var totalBytes = 0;

        while (!decoder.IsEndOfStream)
        {
            var chunk = decoder.ReadFrames(512);
            if (chunk.IsEndOfStream) break;
            totalBytes += chunk.Length;
        }

        Assert.True(totalBytes > 0);
        Assert.True(decoder.IsEndOfStream);
        Assert.True(decoder.ReadFrames(1).IsEndOfStream);
    }

    [Fact]
    public void OutputFormat_MatchesRequestedParameters()
    {
        using var decoder = new AudioDecoder(
            context.Stereo48kWavePath,
            outputSampleRate: 16000,
            outputChannels: 1,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

        Assert.Equal(16000, decoder.OutputFormat.SampleRate);
        Assert.Equal(1, decoder.OutputFormat.Channels);
        Assert.Equal(AVSampleFormat.AV_SAMPLE_FMT_S16, decoder.OutputFormat.SampleFormat);
    }

    [Fact]
    public void GetTotalTime_ReturnsSourceDuration()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);

        Assert.Equal(TimeSpan.FromMilliseconds(300), decoder.GetTotalTime());
    }

    [Fact]
    public void Seek_ToBeginning_ReplaysSameAudio()
    {
        using var decoder = new AudioDecoder(
            context.Mono16kWavePath,
            outputSampleRate: 16000,
            outputChannels: 1,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

        var first = decoder.ReadFrames(256);

        decoder.Seek(TimeSpan.Zero);

        var replay = decoder.ReadFrames(256);

        Assert.Equal(first.Length, replay.Length);
        Assert.True(first.Memory.Span.SequenceEqual(replay.Memory.Span));
    }

    [Fact]
    public void Seek_AfterEndOfStream_CanReadAgain()
    {
        using var decoder = new AudioDecoder(context.Mono16kWavePath);

        while (!decoder.IsEndOfStream)
            decoder.ReadFrames(512);

        var target = TimeSpan.FromMilliseconds(120);
        var actual = decoder.Seek(target);
        var chunk = decoder.ReadFrames(256);

        Assert.Equal(target, actual);
        Assert.False(decoder.IsEndOfStream);
        Assert.True(chunk.Length > 0);
    }
}
