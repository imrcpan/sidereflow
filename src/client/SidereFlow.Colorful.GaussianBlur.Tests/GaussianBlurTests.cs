using BlurAlgorithm = SidereFlow.Colorful.ColorAnalyzer.GaussianBlur;

namespace SidereFlow.Colorful.GaussianBlur.Tests;

public sealed class GaussianBlurTests
{
    [Fact]
    public void Compute_WithSinglePixel_PreservesPixel()
    {
        byte[] bgr = [17, 83, 201];
        var temp = new byte[bgr.Length];

        BlurAlgorithm.Compute(bgr, temp, width: 1);

        Assert.Equal(new byte[] { 17, 83, 201 }, bgr);
    }

    [Fact]
    public void Compute_WithUniformImage_PreservesEveryPixel()
    {
        const int width = 5;
        const int height = 4;
        var bgr = CreateUniformImage(width, height, 31, 127, 229);
        var expected = (byte[])bgr.Clone();
        var temp = new byte[bgr.Length];

        BlurAlgorithm.Compute(bgr, temp, width);

        Assert.Equal(expected, bgr);
    }

    [Fact]
    public void Compute_WithCenteredBlueImpulse_ProducesExpectedBlur()
    {
        const int width = 3;
        var bgr = new byte[width * width * 3];
        bgr[(1 * width + 1) * 3] = byte.MaxValue;
        var temp = new byte[bgr.Length];
        byte[] expectedBlue =
        [
            43, 46, 43,
            46, 49, 46,
            43, 46, 43
        ];

        BlurAlgorithm.Compute(bgr, temp, width);

        for (var pixelIndex = 0; pixelIndex < expectedBlue.Length; pixelIndex++)
        {
            var componentIndex = pixelIndex * 3;
            Assert.Equal(expectedBlue[pixelIndex], bgr[componentIndex]);
            Assert.Equal(0, bgr[componentIndex + 1]);
            Assert.Equal(0, bgr[componentIndex + 2]);
        }
    }

    [Fact]
    public void Compute_WithSameImage_ProducesIdenticalOutput()
    {
        const int width = 4;
        byte[] source =
        [
            4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48,
            52, 56, 60, 64, 68, 72, 76, 80, 84, 88, 92, 96,
            100, 104, 108, 112, 116, 120, 124, 128, 132, 136, 140, 144
        ];
        var first = (byte[])source.Clone();
        var second = (byte[])source.Clone();

        BlurAlgorithm.Compute(first, new byte[first.Length], width);
        BlurAlgorithm.Compute(second, new byte[second.Length], width);

        Assert.Equal(first, second);
    }

    private static byte[] CreateUniformImage(int width, int height, byte b, byte g, byte r)
    {
        var image = new byte[width * height * 3];

        for (var componentIndex = 0; componentIndex < image.Length; componentIndex += 3)
        {
            image[componentIndex] = b;
            image[componentIndex + 1] = g;
            image[componentIndex + 2] = r;
        }

        return image;
    }
}
