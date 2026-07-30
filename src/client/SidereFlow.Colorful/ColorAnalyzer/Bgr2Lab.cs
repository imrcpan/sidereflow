namespace SidereFlow.Colorful.ColorAnalyzer;

public static class Bgr2Lab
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

    public static void Compute(byte[] bgr, float[] lab)
    {
        const float InvXn = 1f / 0.95047f;
        const float InvYn = 1f / 1.00000f;
        const float InvZn = 1f / 1.08883f;

        const float Xr = 0.4124564f;
        const float Xg = 0.3575761f;
        const float Xb = 0.1804375f;

        const float Yr = 0.2126729f;
        const float Yg = 0.7151522f;
        const float Yb = 0.0721750f;

        const float Zr = 0.0193339f;
        const float Zg = 0.1191920f;
        const float Zb = 0.9503041f;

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
            const float Epsilon = 216f / 24389f;
            const float Kappa = 24389f / 27f;

            return t >= Epsilon
                ? MathF.Cbrt(t)
                : (Kappa * t + 16f) / 116f;
        }
    }
}
