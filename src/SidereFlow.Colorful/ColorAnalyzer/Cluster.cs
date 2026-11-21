namespace SidereFlow.Colorful.ColorAnalyzer;

public struct Cluster
{
    public float L;
    public float A;
    public float B;
    public int Count;

    public (byte b, byte g, byte r) ToBgr888()
    {
        return ColorSpace.Lab2Bgr888(L, A, B);
    }

    public string ToHexStr()
    {
        var (b, g, r) = ColorSpace.Lab2Bgr888(L, A, B);
        return $"#{r:X2}{g:X2}{b:X2}";
    }
}
