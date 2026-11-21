using System.Buffers.Binary;

namespace SidereFlow.Playback.Audio;

internal static class PcmUtils
{
    private static float F32Read(Span<byte> pcm)
    {
        return BinaryPrimitives.ReadSingleLittleEndian(pcm);
    }

    private static void F32Write(Span<byte> pcm, float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(pcm, value);
    }

    public static void ScalingPcmF32(Span<byte> pcm, double scalingFactor)
    {
        for (var i = 0; i < pcm.Length; i += 4)
        {
            var raw = F32Read(pcm.Slice(i, 4));
            var processed = raw * (float)scalingFactor;
            var clamped = Math.Clamp(processed, -1, 1);
            F32Write(pcm.Slice(i, 4), clamped);
        }
    }
}
