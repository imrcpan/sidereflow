using SidereFlow.Colorful.ColorAnalyzer;
using KMeansAlgorithm = SidereFlow.Colorful.ColorAnalyzer.KMeans;

namespace SidereFlow.Colorful.KMeans.Tests;

public sealed class KMeansTests
{
    [Fact]
    public void Compute_WithSameInput_ProducesBitIdenticalOutput()
    {
        var lab = CreatePixels(
            (12f, 14f, 16f),
            (20f, 22f, 24f),
            (28f, 30f, 32f),
            (36f, 38f, 40f),
            (44f, 46f, 48f),
            (52f, 54f, 56f),
            (60f, 62f, 64f),
            (68f, 70f, 72f),
            (76f, 78f, 80f),
            (84f, 86f, 88f),
            (92f, 94f, 96f),
            (100f, 102f, 104f));
        var first = new Cluster[KMeansAlgorithm.ClusterCount];
        var second = new Cluster[KMeansAlgorithm.ClusterCount];

        Compute(lab, first);
        Compute(lab, second);

        for (var index = 0; index < KMeansAlgorithm.ClusterCount; index++)
        {
            Assert.Equal(BitConverter.SingleToInt32Bits(first[index].L), BitConverter.SingleToInt32Bits(second[index].L));
            Assert.Equal(BitConverter.SingleToInt32Bits(first[index].A), BitConverter.SingleToInt32Bits(second[index].A));
            Assert.Equal(BitConverter.SingleToInt32Bits(first[index].B), BitConverter.SingleToInt32Bits(second[index].B));
            Assert.Equal(first[index].Count, second[index].Count);
        }
    }

    [Fact]
    public void Compute_WithSingleColor_ProducesOneFullCluster()
    {
        const int pixelCount = 24;
        var lab = CreateRepeatedPixels(pixelCount, 50f, 20f, 30f);
        var clusters = new Cluster[KMeansAlgorithm.ClusterCount];

        Compute(lab, clusters);

        Assert.Equal(pixelCount, clusters[0].Count);
        Assert.Equal(50f, clusters[0].L);
        Assert.Equal(20f, clusters[0].A);
        Assert.Equal(30f, clusters[0].B);
        Assert.All(clusters[1..], cluster => Assert.Equal(0, cluster.Count));
    }

    [Fact]
    public void Compute_WithTwoColors_ProducesTwoMainClusters()
    {
        const int pixelsPerColor = 12;
        var lab = new float[pixelsPerColor * 2 * 3];
        FillPixels(lab.AsSpan(0, pixelsPerColor * 3), 53f, 80f, 67f);
        FillPixels(lab.AsSpan(pixelsPerColor * 3), 32f, 79f, -108f);
        var clusters = new Cluster[KMeansAlgorithm.ClusterCount];

        Compute(lab, clusters);

        Assert.Equal(pixelsPerColor, clusters[0].Count);
        Assert.Equal(pixelsPerColor, clusters[1].Count);
        Assert.Contains(clusters, cluster => cluster.Count == pixelsPerColor && cluster.L == 53f && cluster.A == 80f && cluster.B == 67f);
        Assert.Contains(clusters, cluster => cluster.Count == pixelsPerColor && cluster.L == 32f && cluster.A == 79f && cluster.B == -108f);
    }

    [Fact]
    public void Compute_ClusterCountsSumToPixelCount()
    {
        var lab = CreatePixels(
            (10f, -10f, 5f),
            (11f, -9f, 6f),
            (20f, 5f, -5f),
            (21f, 6f, -4f),
            (30f, 15f, 10f),
            (31f, 16f, 11f),
            (40f, -20f, 20f),
            (41f, -19f, 21f),
            (50f, 25f, -25f),
            (51f, 26f, -24f),
            (60f, 0f, 0f),
            (61f, 1f, 1f));
        var clusters = new Cluster[KMeansAlgorithm.ClusterCount];

        Compute(lab, clusters);

        Assert.Equal(lab.Length / 3, clusters.Sum(cluster => cluster.Count));
        for (var index = 1; index < clusters.Length; index++)
            Assert.True(clusters[index - 1].Count >= clusters[index].Count);
    }

    [Fact]
    public void Compute_WithEmptyClusters_DoesNotFail()
    {
        var lab = CreateRepeatedPixels(KMeansAlgorithm.ClusterCount, 42f, -3f, 7f);
        var clusters = new Cluster[KMeansAlgorithm.ClusterCount];

        var exception = Record.Exception(() => Compute(lab, clusters));

        Assert.Null(exception);
        Assert.Equal(KMeansAlgorithm.ClusterCount, clusters.Sum(cluster => cluster.Count));
        Assert.Equal(KMeansAlgorithm.ClusterCount - 1, clusters.Count(cluster => cluster.Count == 0));
    }

    [Fact]
    public void Compute_WithInvalidBuffers_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => KMeansAlgorithm.Compute(
            new float[7],
            new byte[7],
            new Cluster[KMeansAlgorithm.ClusterCount]));
        Assert.Throws<ArgumentException>(() => KMeansAlgorithm.Compute(
            new float[18],
            new byte[18],
            new Cluster[KMeansAlgorithm.ClusterCount - 1]));
        Assert.Throws<ArgumentException>(() => KMeansAlgorithm.Compute(
            new float[15],
            new byte[15],
            new Cluster[KMeansAlgorithm.ClusterCount]));
        Assert.Throws<ArgumentException>(() => KMeansAlgorithm.Compute(
            new float[18],
            new byte[5],
            new Cluster[KMeansAlgorithm.ClusterCount]));
    }

    private static void Compute(float[] lab, Cluster[] clusters)
    {
        var temp = new byte[lab.Length];
        KMeansAlgorithm.Compute(lab, temp, clusters);
    }

    private static float[] CreatePixels(params (float L, float A, float B)[] pixels)
    {
        var lab = new float[pixels.Length * 3];

        for (var pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
        {
            var componentIndex = pixelIndex * 3;
            lab[componentIndex] = pixels[pixelIndex].L;
            lab[componentIndex + 1] = pixels[pixelIndex].A;
            lab[componentIndex + 2] = pixels[pixelIndex].B;
        }

        return lab;
    }

    private static float[] CreateRepeatedPixels(int pixelCount, float l, float a, float b)
    {
        var lab = new float[pixelCount * 3];
        FillPixels(lab, l, a, b);
        return lab;
    }

    private static void FillPixels(Span<float> lab, float l, float a, float b)
    {
        for (var componentIndex = 0; componentIndex < lab.Length; componentIndex += 3)
        {
            lab[componentIndex] = l;
            lab[componentIndex + 1] = a;
            lab[componentIndex + 2] = b;
        }
    }
}
