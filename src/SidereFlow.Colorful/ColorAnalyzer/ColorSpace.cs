namespace SidereFlow.Colorful.ColorAnalyzer;

internal static class ColorSpace
{
    private static readonly float[] srgbToLinearLut = BuildSrgbToLinearLut();

    private static float[] BuildSrgbToLinearLut()
    {
        var lut = new float[256];

        for (var i = 0; i < 256; i++)
        {
            var c = i / 255f;

            lut[i] = c <= 0.04045f
                ? c / 12.92f
                : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        }

        return lut;
    }

    private const float InvXn = 1f / 0.95047f;
    private const float InvYn = 1f / 1.00000f;
    private const float InvZn = 1f / 1.08883f;

    private const float Xr = 0.4124564f;
    private const float Xg = 0.3575761f;
    private const float Xb = 0.1804375f;

    private const float Yr = 0.2126729f;
    private const float Yg = 0.7151522f;
    private const float Yb = 0.0721750f;

    private const float Zr = 0.0193339f;
    private const float Zg = 0.1191920f;
    private const float Zb = 0.9503041f;

    private const float Epsilon = 216f / 24389f;
    private const float Kappa = 24389f / 27f;


    public static void Bgr2Lab(Span<byte> bgr, Span<float> lab)
    {
        for (var i = 0; i < bgr.Length; i += 3)
        {
            var b = srgbToLinearLut[bgr[i]];
            var g = srgbToLinearLut[bgr[i + 1]];
            var r = srgbToLinearLut[bgr[i + 2]];

            // Linear RGB → XYZ
            var x = (Xr * r + Xg * g + Xb * b) * InvXn;
            var y = (Yr * r + Yg * g + Yb * b) * InvYn;
            var z = (Zr * r + Zg * g + Zb * b) * InvZn;

            // XYZ → Lab
            var fx = LabF(x);
            var fy = LabF(y);
            var fz = LabF(z);

            lab[i] = 116f * fy - 16f;
            lab[i + 1] = 500f * (fx - fy);
            lab[i + 2] = 200f * (fy - fz);
        }
        return;

        static float LabF(float t)
        {
            return t >= Epsilon
                ? MathF.Cbrt(t)
                : (Kappa * t + 16f) / 116f;
        }
    }

    public static (byte b, byte g, byte r) Lab2Bgr888(float l, float a, float b)
    {
        const float Xn = 0.95047f;
        const float Yn = 1.00000f;
        const float Zn = 1.08883f;

        // Lab -> XYZ
        var fy = (l + 16f) / 116f;
        var fx = fy + a / 500f;
        var fz = fy - b / 200f;

        var x = Xn * LabFInv(fx);
        var y = Yn * LabFInv(fy);
        var z = Zn * LabFInv(fz);

        // XYZ -> Linear RGB
        var r =
            3.2404542f * x
            - 1.5371385f * y
            - 0.4985314f * z;

        var g =
            -0.9692660f * x
            + 1.8760108f * y
            + 0.0415560f * z;

        var blue =
            0.0556434f * x
            - 0.2040259f * y
            + 1.0572252f * z;

        // Linear RGB -> sRGB
        r = LinearToSrgb(r);
        g = LinearToSrgb(g);
        blue = LinearToSrgb(blue);

        return (
            ToByte(blue),
            ToByte(g),
            ToByte(r)
        );

        static byte ToByte(float c)
        {
            c = Math.Clamp(c, 0f, 1f);
            return (byte)(c * 255f + 0.5f);
        }

        static float LinearToSrgb(float c)
        {
            return c <= 0.0031308f
                ? c * 12.92f
                : 1.055f * MathF.Pow(c, 1f / 2.4f) - 0.055f;
        }

        static float LabFInv(float t)
        {
            var t3 = t * t * t;
            return t3 > Epsilon
                ? t3
                : (116f * t - 16f) / Kappa;
        }
    }

    public static void Bgr8888toBgr888(Span<byte> img, int pixel)
    {
        for (var i = 0; i < pixel; i++)
        {
            var idx888 = i * 3;
            var idx8888 = i * 4;
            img[idx888 + 0] = img[idx8888 + 0];
            img[idx888 + 1] = img[idx8888 + 1];
            img[idx888 + 2] = img[idx8888 + 2];
        }
    }
}
