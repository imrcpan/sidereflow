using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Tests.FFmpeg;

[Collection(FFmpegNativeCollection.Name)]
public sealed class AudioDecoderCoreTests
{
    private readonly FFmpegTestContext context;

    public AudioDecoderCoreTests(FFmpegTestContext context)
    {
        this.context = context;
    }

    [Fact]
    public void Constructor_WithEmptyPath_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new AudioDecoderCore("", 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16));
    }

    [Fact]
    public void Constructor_WithNonPositiveSampleRate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AudioDecoderCore(context.Mono16kWavePath, 0, 2, AVSampleFormat.AV_SAMPLE_FMT_S16));
    }

    [Fact]
    public void Constructor_WithNonPositiveChannels_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AudioDecoderCore(context.Mono16kWavePath, 48000, 0, AVSampleFormat.AV_SAMPLE_FMT_S16));
    }

    [Fact]
    public void ReadInto_WithEmptySpan_ReturnsZero()
    {
        using var reader = new AudioDecoderCore(
            context.Mono16kWavePath, 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16);

        Assert.Equal(0, reader.ReadInto(Span<byte>.Empty));
    }

    [Fact]
    public void ReadInto_AfterDispose_Throws()
    {
        var reader = new AudioDecoderCore(
            context.Mono16kWavePath, 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16);
        reader.Dispose();

        Assert.Throws<ObjectDisposedException>(() => reader.ReadInto(new byte[4]));
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var reader = new AudioDecoderCore(
            context.Mono16kWavePath, 48000, 2, AVSampleFormat.AV_SAMPLE_FMT_S16);
        reader.Dispose();
        reader.Dispose();
    }

    [Fact]
    public void ReadInto_WithMisalignedDestination_ThrowsArgumentException()
    {
        using var reader = new AudioDecoderCore(
            context.Mono16kWavePath,
            outputSampleRate: 48000,
            outputChannels: 2,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

        var buffer = new byte[reader.OutputFormat.BlockAlign - 1];

        Assert.Throws<ArgumentException>(() => reader.ReadInto(buffer));
    }

    [Fact]
    public void ReadInto_CanReadSmallChunksUntilEndOfStream()
    {
        using var reader = new AudioDecoderCore(
            context.Mono16kWavePath,
            outputSampleRate: 48000,
            outputChannels: 2,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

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
        using var reader = new AudioDecoderCore(
            context.Stereo48kWavePath,
            outputSampleRate: 48000,
            outputChannels: 2,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

        var buffer = new byte[reader.OutputFormat.BlockAlign * 32_768];
        var bytesRead = reader.ReadInto(buffer);

        Assert.True(bytesRead > 0);
        Assert.Equal(0, bytesRead % reader.OutputFormat.BlockAlign);
    }

    [Fact]
    public void Seek_ToBeginning_ReplaysSameAudio()
    {
        using var reader = new AudioDecoderCore(
            context.Mono16kWavePath,
            outputSampleRate: 16000,
            outputChannels: 1,
            outputSampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

        var first = new byte[reader.OutputFormat.BlockAlign * 256];
        var replay = new byte[reader.OutputFormat.BlockAlign * 256];

        var firstBytes = reader.ReadInto(first);
        reader.Seek(TimeSpan.Zero);
        var replayBytes = reader.ReadInto(replay);

        Assert.Equal(firstBytes, replayBytes);
        Assert.True(first.AsSpan(0, firstBytes).SequenceEqual(replay.AsSpan(0, replayBytes)));
    }
}
