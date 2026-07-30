namespace SidereFlow.Colorful.ColorAnalyzer;

public struct Cluster
{
    public float L;
    public float A;
    public float B;
    public int Count;
}

public static class KMeans
{
    public const int ClusterCount = 6;

    public static void Compute(Span<float> lab, Span<Cluster> outBuffer)
    {
        // lab: L, A, B, L, A, B, ...
        if (lab.Length % 3 != 0)
            throw new ArgumentException("KMeans incoming data length must be a multiple of 3.");
        if (outBuffer.Length != 6)
            throw new ArgumentException("KMeans clusters out buffer length must be 6.");
    }
}
