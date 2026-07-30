using System.Buffers;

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
    private const int ComponentCount = 3;
    private const int MaxIterations = 10;
    private const int StackLabelLimit = 16 * 1024;

    public static void Compute(Span<float> lab, Span<Cluster> outBuffer)
    {
        if (lab.Length % ComponentCount != 0)
            throw new ArgumentException("KMeans incoming data length must be a multiple of 3.", nameof(lab));
        if (outBuffer.Length != ClusterCount)
            throw new ArgumentException($"KMeans clusters out buffer length must be {ClusterCount}.", nameof(outBuffer));

        var pixelCount = lab.Length / ComponentCount;
        if (pixelCount < ClusterCount)
            throw new ArgumentException($"KMeans requires at least {ClusterCount} pixels.", nameof(lab));

        Initialize(lab, outBuffer, pixelCount);

        byte[]? rentedLabels = null;
        Span<byte> labels = pixelCount <= StackLabelLimit
            ? stackalloc byte[pixelCount]
            : (rentedLabels = ArrayPool<byte>.Shared.Rent(pixelCount));
        labels = labels[..pixelCount];
        labels.Fill(byte.MaxValue);

        try
        {
            Span<Accumulator> accumulators = stackalloc Accumulator[ClusterCount];

            for (var iteration = 0; iteration < MaxIterations; iteration++)
            {
                accumulators.Clear();
                var changed = Assign(lab, outBuffer, labels, accumulators, pixelCount);
                Update(outBuffer, accumulators);

                if (changed == 0)
                    break;
            }

            SortByCount(outBuffer);
        }
        finally
        {
            if (rentedLabels is not null)
                ArrayPool<byte>.Shared.Return(rentedLabels);
        }
    }

    private static void Initialize(ReadOnlySpan<float> lab, Span<Cluster> clusters, int pixelCount)
    {
        var step = pixelCount / ClusterCount;

        for (var clusterIndex = 0; clusterIndex < ClusterCount; clusterIndex++)
        {
            var componentIndex = clusterIndex * step * ComponentCount;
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
        Span<Accumulator> accumulators,
        int pixelCount)
    {
        var changed = 0;

        for (var pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
        {
            var componentIndex = pixelIndex * ComponentCount;
            var l = lab[componentIndex];
            var a = lab[componentIndex + 1];
            var b = lab[componentIndex + 2];
            var clusterIndex = FindNearestCluster(l, a, b, clusters);

            if (labels[pixelIndex] != clusterIndex)
            {
                labels[pixelIndex] = (byte)clusterIndex;
                changed++;
            }

            accumulators[clusterIndex].SumL += l;
            accumulators[clusterIndex].SumA += a;
            accumulators[clusterIndex].SumB += b;
            accumulators[clusterIndex].Count++;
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

    private static void Update(Span<Cluster> clusters, ReadOnlySpan<Accumulator> accumulators)
    {
        for (var clusterIndex = 0; clusterIndex < ClusterCount; clusterIndex++)
        {
            var accumulator = accumulators[clusterIndex];
            if (accumulator.Count > 0)
            {
                clusters[clusterIndex].L = accumulator.SumL / accumulator.Count;
                clusters[clusterIndex].A = accumulator.SumA / accumulator.Count;
                clusters[clusterIndex].B = accumulator.SumB / accumulator.Count;
            }

            clusters[clusterIndex].Count = accumulator.Count;
        }
    }

    private static void SortByCount(Span<Cluster> clusters)
    {
        for (var index = 1; index < ClusterCount; index++)
        {
            var cluster = clusters[index];
            var insertionIndex = index;

            while (insertionIndex > 0 && clusters[insertionIndex - 1].Count < cluster.Count)
            {
                clusters[insertionIndex] = clusters[insertionIndex - 1];
                insertionIndex--;
            }

            clusters[insertionIndex] = cluster;
        }
    }

    private struct Accumulator
    {
        public float SumL;
        public float SumA;
        public float SumB;
        public int Count;
    }
}
