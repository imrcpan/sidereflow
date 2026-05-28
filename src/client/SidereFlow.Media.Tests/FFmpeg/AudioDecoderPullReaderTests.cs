using FFmpeg.AutoGen;

namespace SidereFlow.Media.Tests.FFmpeg;

[Collection(FFmpegNativeCollection.Name)]
public sealed class AudioDecoderPullReaderTests
{
    private readonly FFmpegTestContext context;

    public AudioDecoderPullReaderTests(FFmpegTestContext context)
    {
        this.context = context;
    }

    [Fact]
    public void ReadInto_WithMisalignedDestination_ThrowsArgumentException()
    {
        using var reader = new AudioDecoderPullReader(
            context.Mono16kWavePath,
            outputSampleRate: 48000,
            outputChannels: 2,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16,
            ffmpegRootPath: null);

        var buffer = new byte[reader.OutputFormat.BlockAlign - 1];

        Assert.Throws<ArgumentException>(() => reader.ReadInto(buffer));
    }

    [Fact]
    public void ReadInto_CanReadSmallChunksUntilEndOfStream()
    {
        using var reader = new AudioDecoderPullReader(
            context.Mono16kWavePath,
            outputSampleRate: 48000,
            outputChannels: 2,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16,
            ffmpegRootPath: null);

        var buffer = new byte[reader.OutputFormat.BlockAlign * 257];
        var totalBytes = 0;
        var iterations = 0;

        while (!reader.IsEndOfStream)
        {
            var bytesRead = reader.ReadInto(buffer);
            iterations++;

            if (bytesRead == 0)
                break;

            Assert.Equal(0, bytesRead % reader.OutputFormat.BlockAlign);
            totalBytes += bytesRead;
        }

        Assert.True(iterations > 0);
        Assert.True(totalBytes > 0);
        Assert.True(reader.IsEndOfStream);
        Assert.Equal(0, reader.ReadInto(buffer));
    }

    [Fact]
    public void ReadInto_CanReadLargeSingleChunk()
    {
        using var reader = new AudioDecoderPullReader(
            context.Stereo48kWavePath,
            outputSampleRate: 48000,
            outputChannels: 2,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16,
            ffmpegRootPath: null);

        var buffer = new byte[reader.OutputFormat.BlockAlign * 32_768];
        var bytesRead = reader.ReadInto(buffer);

        Assert.True(bytesRead > 0);
        Assert.Equal(0, bytesRead % reader.OutputFormat.BlockAlign);
    }
}
