using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Tests.FFmpeg;

[Collection(FFmpegNativeCollection.Name)]
public sealed class FFmpegSwrContextTests
{
    private readonly FFmpegTestContext context;

    public FFmpegSwrContextTests(FFmpegTestContext context)
    {
        this.context = context;
    }

    [Fact]
    public unsafe void SwrContext_CanConvertDecodedMonoFrameToStereo48kS16()
    {
        using var decoder = new OpenedAudioDecoder(context.Mono16kWavePath);
        Assert.True(decoder.TryReadNextFrame());

        using var swrContext = new FFmpegSwrContext(
            decoder.CodecContext,
            outputSampleRate: 48000,
            outputChannels: 2,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

        var converted = swrContext.Convert(decoder.Frame);
        var drained = swrContext.Drain();

        Assert.Equal(2, swrContext.outputChannels);
        Assert.Equal(48000, swrContext.outputSampleRate);
        Assert.Equal(AVSampleFormat.AV_SAMPLE_FMT_S16, swrContext.outputSampleFormat);
        Assert.NotEmpty(converted);
        Assert.Equal(0, converted.Length % 4);
        Assert.Equal(0, drained.Length % 4);
    }
}
