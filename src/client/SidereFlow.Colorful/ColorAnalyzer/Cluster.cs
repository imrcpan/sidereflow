namespace SidereFlow.Colorful.ColorAnalyzer;

public struct Cluster
{
    public float L;
    public float A;
    public float B;
    public int Count;

    public (byte b, byte g, byte r) ToBgr888()
    {
        return Lab.Lab2Bgr888(L, A, B);
    }
}
