using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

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
    public void Constructor_WithEmptyPath_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new AudioDecoderPullReader("", 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16, null));
    }

    [Fact]
    public void Constructor_WithNonPositiveSampleRate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AudioDecoderPullReader(context.Mono16kWavePath, 0, 2, AVSampleFormat.AV_SAMPLE_FMT_S16, null));
    }

    [Fact]
    public void Constructor_WithNonPositiveChannels_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AudioDecoderPullReader(context.Mono16kWavePath, 48000, 0, AVSampleFormat.AV_SAMPLE_FMT_S16, null));
    }

    [Fact]
    public void ReadInto_WithEmptySpan_ReturnsZero()
    {
        using var reader = new AudioDecoderPullReader(
            context.Mono16kWavePath, 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16, null);

        Assert.Equal(0, reader.ReadInto(Span<byte>.Empty));
    }

    [Fact]
    public void ReadInto_AfterDispose_Throws()
    {
        var reader = new AudioDecoderPullReader(
            context.Mono16kWavePath, 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16, null);
        reader.Dispose();

        Assert.Throws<ObjectDisposedException>(() => reader.ReadInto(new byte[4]));
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var reader = new AudioDecoderPullReader(
            context.Mono16kWavePath, 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16, null);
        reader.Dispose();
        reader.Dispose();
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
