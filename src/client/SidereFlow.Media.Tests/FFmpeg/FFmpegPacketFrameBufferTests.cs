using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using SidereFlow.Media.FFmpeg;

namespace SidereFlow.Media.Tests.FFmpeg;

[Collection(FFmpegNativeCollection.Name)]
public sealed unsafe class FFmpegPacketFrameBufferTests
{
    [Fact]
    public void PacketAndFrame_CanAllocateUnrefAndDisposeRepeatedly()
    {
        var packet = new FFmpegPacket();
        var frame = new FFmpegFrame();

        Assert.NotEqual(nint.Zero, (nint)packet.pointer);
        Assert.NotEqual(nint.Zero, (nint)frame.pointer);

        packet.Unref();
        frame.Unref();

        frame.Dispose();
        frame.Dispose();
        packet.Dispose();
        packet.Dispose();
    }

    [Fact]
    public void AudioBuffer_CopyToManaged_WithZeroSamples_ReturnsEmpty()
    {
        using var buffer = new FFmpegAudioBuffer(
            channels: 2,
            capacitySamples: 8,
            sampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

        Assert.Empty(buffer.CopyToManaged(0));
    }

    [Fact]
    public void AudioBuffer_CopyToManaged_RoundTripsKnownBytes()
    {
        using var buffer = new FFmpegAudioBuffer(
            channels: 2,
            capacitySamples: 4,
            sampleFormat: AVSampleFormat.AV_SAMPLE_FMT_S16);

        var expected = Enumerable.Range(1, buffer.GetBufferSize(4))
            .Select(value => (byte)value)
            .ToArray();

        Marshal.Copy(expected, 0, (nint)buffer.pointer[0], expected.Length);

        var copied = buffer.CopyToManaged(4);

        Assert.Equal(expected, copied);
    }
}
