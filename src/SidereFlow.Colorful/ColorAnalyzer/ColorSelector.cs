namespace SidereFlow.Colorful.ColorAnalyzer;

internal struct ColorScoreFactor
{
    public double CountPercent;
    public double Chroma;
    public double Bright;
}

internal static class ColorSelector
{
    public static void Sort(Span<Cluster> clusters, Span<double> scores, int pixelCount)
    {
        Span<ColorScoreFactor> factors = stackalloc ColorScoreFactor[KMeans.ClusterCount];
        ComputeNormalizedFactors(clusters, factors, pixelCount);
        SortClusters(clusters, factors, scores);
    }

    private static void ComputeNormalizedFactors(Span<Cluster> clusters, Span<ColorScoreFactor> factors, int pixelCount)
    {
        var min = new ColorScoreFactor
        {
            Chroma = double.MaxValue,
            Bright = double.MaxValue,
        };
        var max = new ColorScoreFactor
        {
            Chroma = 0,
            Bright = 0,
        };
        for (var i = 0; i < KMeans.ClusterCount; i++)
        {
            var a = clusters[i].A;
            var b = clusters[i].B;
            factors[i].Chroma = Math.Sqrt(a * a + b * b);
            factors[i].Bright = clusters[i].L;
            factors[i].CountPercent = (double)clusters[i].Count / pixelCount;
            SetMinMax(factors[i].Chroma, ref min.Chroma, ref max.Chroma);
            SetMinMax(factors[i].Bright, ref min.Bright, ref max.Bright);
        }
        for (var i = 0; i < KMeans.ClusterCount; i++)
        {
            MinMaxNormalize(ref factors[i].Chroma, min.Chroma, max.Chroma);
            MinMaxNormalize(ref factors[i].Bright, min.Bright, max.Bright);
        }
    }

    private static void SetMinMax(double value, ref double min, ref double max)
    {
        if (value < min) min = value;
        if (value > max) max = value;
    }

    private static void MinMaxNormalize(ref double value, double min, double max)
    {
        if (max <= min)
        {
            value = 0;
            return;
        }
        value = (value - min) / (max - min);
    }

    private static void SortClusters(
        Span<Cluster> clusters,
        Span<ColorScoreFactor> factors,
        Span<double> scores)
    {
        for (var i = 0; i < KMeans.ClusterCount; i++)
        {
            scores[i] = Score.Compute(clusters[i], factors[i]);
        }
        scores.Sort(clusters);
        scores.Reverse();
        clusters.Reverse();
    }
}
