namespace SidereFlow.Colorful.ColorAnalyzer;

internal static class GaussianBlur
{
    public static void Compute(byte[] bgr, byte[] temp, int width)
    {
        BoxBlurHorizontal(bgr, temp, width, width, 1);
        BoxBlurVertical(temp, bgr, width, width, 1);
        BoxBlurHorizontal(bgr, temp, width, width, 1);
        BoxBlurVertical(temp, bgr, width, width, 1);
    }

    private static void BoxBlurHorizontal(
        byte[] src,
        byte[] dst,
        int width,
        int height,
        int radius)
    {
        for (var y = 0; y < height; y++)
        {
            var row = y * width * 3;

            for (var x = 0; x < width; x++)
            {
                var left = Math.Max(0, x - radius);
                var right = Math.Min(width - 1, x + radius);
                var count = right - left + 1;

                var b = 0;
                var g = 0;
                var r = 0;

                for (var xx = left; xx <= right; xx++)
                {
                    var srcPixel = row + xx * 3;

                    b += src[srcPixel];
                    g += src[srcPixel + 1];
                    r += src[srcPixel + 2];
                }

                var dstPixel = row + x * 3;

                dst[dstPixel] = (byte)(b / count);
                dst[dstPixel + 1] = (byte)(g / count);
                dst[dstPixel + 2] = (byte)(r / count);
            }
        }
    }

    private static void BoxBlurVertical(
        byte[] src,
        byte[] dst,
        int width,
        int height,
        int radius)
    {
        for (var y = 0; y < height; y++)
        {
            var top = Math.Max(0, y - radius);
            var bottom = Math.Min(height - 1, y + radius);

            for (var x = 0; x < width; x++)
            {
                var b = 0;
                var g = 0;
                var r = 0;
                var count = 0;

                var columnOffset = x * 3;

                for (var yy = top; yy <= bottom; yy++)
                {
                    var pixel = yy * width * 3 + columnOffset;

                    b += src[pixel];
                    g += src[pixel + 1];
                    r += src[pixel + 2];
                    count++;
                }

                var dstPixel = y * width * 3 + columnOffset;

                dst[dstPixel] = (byte)(b / count);
                dst[dstPixel + 1] = (byte)(g / count);
                dst[dstPixel + 2] = (byte)(r / count);
            }
        }
    }
}
