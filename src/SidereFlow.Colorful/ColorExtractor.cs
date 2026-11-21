using SidereFlow.Colorful.ColorAnalyzer;
using SidereFlow.Infra.Performance;

namespace SidereFlow.Colorful;

public class ColorExtractor
{
    public readonly byte[] imgBuffer = new byte[128 * 128 * 4];
    public readonly byte[] tempBuffer = new byte[128 * 128 * 3];
    public readonly float[] labBuffer = new float[128 * 128 * 3];

    public readonly Cluster[] clusterBuffer = new Cluster[KMeans.ClusterCount];
    public readonly double[] scoreBuffer = new double[KMeans.ClusterCount];

    private readonly PerfItem perfCompute = PerfMeasurer.Get(
        "SidereFlow.Colorful.ColorExtractor.Compute");

    public void Compute(int width)
    {
        // cover: BGR888 128x128 or 96x96
        perfCompute.Start();
        var dataCount = width * width * 3;
        if (imgBuffer.Length < dataCount)
            throw new ArgumentException("Invalid image size arg.");
        GaussianBlur.Compute(imgBuffer, tempBuffer, width);
        ColorSpace.Bgr2Lab(imgBuffer.AsSpan(0, dataCount), labBuffer.AsSpan(0, dataCount));
        KMeans.Compute(labBuffer.AsSpan(0, dataCount), tempBuffer, clusterBuffer);
        ColorSelector.Sort(clusterBuffer, scoreBuffer, width * width);
        perfCompute.End();
    }
}
