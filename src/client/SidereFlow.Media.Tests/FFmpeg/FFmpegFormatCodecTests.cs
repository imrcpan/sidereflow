using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Tests.FFmpeg;

[Collection(FFmpegNativeCollection.Name)]
public sealed unsafe class FFmpegFormatCodecTests
{
    private readonly FFmpegTestContext context;

    public FFmpegFormatCodecTests(FFmpegTestContext context)
    {
        this.context = context;
    }

    [Fact]
    public void FormatContext_WithMissingFile_ThrowsFfmpegException()
    {
        var missingPath = Path.Combine(context.TempDirectory, "missing.wav");

        var exception = Assert.Throws<FFmpegException>(() => new FFmpegFormatContext(missingPath));

        Assert.Contains("open audio source", exception.Message);
    }

    [Fact]
    public void FormatContext_CanOpenWaveAndFindAudioStream()
    {
        using var formatContext = new FFmpegFormatContext(context.Mono16kWavePath);

        var streamIndex = formatContext.FindBestAudioStream(out var codec);
        var stream = formatContext.GetStream(streamIndex);

        Assert.True(streamIndex >= 0);
        Assert.NotEqual(nint.Zero, (nint)codec);
        Assert.NotEqual(nint.Zero, (nint)stream);
        Assert.Equal(AVMediaType.AVMEDIA_TYPE_AUDIO, stream->codecpar->codec_type);
        Assert.Equal(16000, stream->codecpar->sample_rate);
    }

    [Fact]
    public void CodecContext_EnsureAudioChannelLayout_RestoresFromCodecParameters()
    {
        using var decoder = new OpenedAudioDecoder(context.Mono16kWavePath);

        var stream = decoder.FormatContext.GetStream(decoder.StreamIndex);
        var expectedChannels = stream->codecpar->ch_layout.nb_channels;
        decoder.CodecContext.pointer->ch_layout = default;
        decoder.CodecContext.EnsureAudioChannelLayout(stream->codecpar);

        Assert.True(decoder.CodecContext.ChannelLayout.nb_channels > 0);
        Assert.Equal(expectedChannels, decoder.CodecContext.ChannelLayout.nb_channels);
    }

    [Fact]
    public void CodecContext_ReceiveFrame_BeforeSendPacket_ReturnsAgain()
    {
        using var decoder = new OpenedAudioDecoder(context.Mono16kWavePath);

        var result = decoder.CodecContext.ReceiveFrame(decoder.Frame);

        Assert.True(FFmpegError.IsEAGAIN(result));
    }

    [Fact]
    public void CodecContext_CanDecodeFirstFrame()
    {
        using var decoder = new OpenedAudioDecoder(context.Mono16kWavePath);

        Assert.True(decoder.TryReadNextFrame());
        Assert.True(decoder.Frame.SampleCount > 0);
        Assert.True(decoder.Frame.SampleRate > 0);
        Assert.True(decoder.Frame.ChannelLayout.nb_channels > 0);
        Assert.True(decoder.Frame.SampleFormat >= 0);
    }
}
