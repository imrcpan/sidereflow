namespace SidereFlow.Colorful.ColorAnalyzer;

internal static class KMeans
{
    public const int ClusterCount = 6;
    private const int MaxIterations = 10;

    public static void Compute(Span<float> lab, Span<byte> temp, Span<Cluster> outBuffer)
    {
        if (lab.Length % 3 != 0)
            throw new ArgumentException("KMeans incoming data length must be a multiple of 3.");
        if (outBuffer.Length != ClusterCount)
            throw new ArgumentException($"KMeans clusters out buffer length must be {ClusterCount}.");

        var pixelCount = lab.Length / 3;
        if (pixelCount < ClusterCount)
            throw new ArgumentException($"KMeans requires at least {ClusterCount} pixels.");
        if (temp.Length < pixelCount)
            throw new ArgumentException("KMeans temporary buffer must contain at least one byte per pixel.");

        Init(lab, outBuffer, pixelCount);

        var labels = temp.Slice(0, pixelCount);
        labels.Fill(byte.MaxValue);

        Span<Cluster> sumBuffer = stackalloc Cluster[ClusterCount];

        for (var iteration = 0; iteration < MaxIterations; iteration++)
        {
            sumBuffer.Clear();
            var changed = Assign(lab, outBuffer, labels, sumBuffer, pixelCount);
            if (changed == 0)
                break;
            Update(outBuffer, sumBuffer);
        }
    }

    private static void Init(ReadOnlySpan<float> lab, Span<Cluster> clusters, int pixelCount)
    {
        var step = pixelCount / ClusterCount;

        for (var clusterIndex = 0; clusterIndex < ClusterCount; clusterIndex++)
        {
            var componentIndex = clusterIndex * step * 3;
            clusters[clusterIndex] = new Cluster
            {
                L = lab[componentIndex],
                A = lab[componentIndex + 1],
                B = lab[componentIndex + 2],
                Count = 0
            };
        }
    }

    private static int Assign(
        ReadOnlySpan<float> lab,
        ReadOnlySpan<Cluster> clusters,
        Span<byte> labels,
        Span<Cluster> clusterSumBuffer,
        int pixelCount)
    {
        var changed = 0;

        for (var pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
        {
            var componentIndex = pixelIndex * 3;
            var l = lab[componentIndex];
            var a = lab[componentIndex + 1];
            var b = lab[componentIndex + 2];
            var clusterIndex = FindNearestCluster(l, a, b, clusters);

            if (labels[pixelIndex] != clusterIndex)
            {
                labels[pixelIndex] = (byte)clusterIndex;
                changed++;
            }

            clusterSumBuffer[clusterIndex].L += l;
            clusterSumBuffer[clusterIndex].A += a;
            clusterSumBuffer[clusterIndex].B += b;
            clusterSumBuffer[clusterIndex].Count++;
        }

        return changed;
    }

    private static int FindNearestCluster(float l, float a, float b, ReadOnlySpan<Cluster> clusters)
    {
        var nearestCluster = 0;
        var nearestDistance = DistanceSquared(l, a, b, clusters[0]);

        for (var clusterIndex = 1; clusterIndex < ClusterCount; clusterIndex++)
        {
            var distance = DistanceSquared(l, a, b, clusters[clusterIndex]);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestCluster = clusterIndex;
            }
        }

        return nearestCluster;
    }

    private static float DistanceSquared(float l, float a, float b, Cluster cluster)
    {
        var deltaL = l - cluster.L;
        var deltaA = a - cluster.A;
        var deltaB = b - cluster.B;
        return deltaL * deltaL + deltaA * deltaA + deltaB * deltaB;
    }

    private static void Update(Span<Cluster> clusters, ReadOnlySpan<Cluster> clusterSums)
    {
        for (var clusterIndex = 0; clusterIndex < ClusterCount; clusterIndex++)
        {
            var clusterSum = clusterSums[clusterIndex];
            if (clusterSum.Count > 0)
            {
                clusters[clusterIndex].L = clusterSum.L / clusterSum.Count;
                clusters[clusterIndex].A = clusterSum.A / clusterSum.Count;
                clusters[clusterIndex].B = clusterSum.B / clusterSum.Count;
            }

            clusters[clusterIndex].Count = clusterSum.Count;
        }
    }
}
