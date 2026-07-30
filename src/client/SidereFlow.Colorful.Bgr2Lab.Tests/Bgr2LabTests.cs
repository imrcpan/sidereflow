using Converter = SidereFlow.Colorful.ColorAnalyzer.Bgr2Lab;

namespace SidereFlow.Colorful.Bgr2Lab.Tests;

public sealed class Bgr2LabTests
{
    [Fact]
    public void Compute_WithBlackAndWhite_ProducesExpectedLightness()
    {
        byte[] bgr =
        [
            0, 0, 0,
            255, 255, 255
        ];
        var lab = new float[bgr.Length];

        Converter.Compute(bgr, lab);

        AssertLab(lab, 0, 0f, 0f, 0f, 0.0001f);
        AssertLab(lab, 1, 100f, 0f, 0f, 0.001f);
    }

    [Fact]
    public void Compute_WithPrimaryColors_UsesBgrChannelOrder()
    {
        byte[] bgr =
        [
            0, 0, 255,
            0, 255, 0,
            255, 0, 0
        ];
        var lab = new float[bgr.Length];

        Converter.Compute(bgr, lab);

        AssertLab(lab, 0, 53.2408f, 80.0925f, 67.2032f, 0.002f);
        AssertLab(lab, 1, 87.7347f, -86.1827f, 83.1793f, 0.002f);
        AssertLab(lab, 2, 32.2970f, 79.1875f, -107.8602f, 0.002f);
    }

    [Fact]
    public void Compute_WithNeutralGray_StaysNearNeutralAxis()
    {
        byte[] bgr = [128, 128, 128];
        var lab = new float[bgr.Length];

        Converter.Compute(bgr, lab);

        Assert.InRange(lab[0], 53.58f, 53.59f);
        Assert.InRange(MathF.Abs(lab[1]), 0f, 0.001f);
        Assert.InRange(MathF.Abs(lab[2]), 0f, 0.001f);
    }

    [Fact]
    public void Compute_WithSamePixels_ProducesBitIdenticalOutput()
    {
        byte[] bgr =
        [
            12, 34, 56,
            78, 90, 123,
            145, 167, 189,
            210, 222, 234
        ];
        var first = new float[bgr.Length];
        var second = new float[bgr.Length];

        Converter.Compute(bgr, first);
        Converter.Compute(bgr, second);

        for (var index = 0; index < first.Length; index++)
            Assert.Equal(BitConverter.SingleToInt32Bits(first[index]), BitConverter.SingleToInt32Bits(second[index]));
    }

    private static void AssertLab(
        float[] lab,
        int pixelIndex,
        float expectedL,
        float expectedA,
        float expectedB,
        float tolerance)
    {
        var componentIndex = pixelIndex * 3;
        Assert.InRange(MathF.Abs(lab[componentIndex] - expectedL), 0f, tolerance);
        Assert.InRange(MathF.Abs(lab[componentIndex + 1] - expectedA), 0f, tolerance);
        Assert.InRange(MathF.Abs(lab[componentIndex + 2] - expectedB), 0f, tolerance);
    }
}
