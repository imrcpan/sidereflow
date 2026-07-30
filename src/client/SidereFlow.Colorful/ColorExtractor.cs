using SidereFlow.Colorful.ColorAnalyzer;

namespace SidereFlow.Colorful;

public class ColorExtractor
{
    private readonly byte[] imgBuffer = new byte[128 * 128 * 3];
    private readonly byte[] tempBuffer = new byte[128 * 128 * 3];
    private readonly float[] labBuffer = new float[128 * 128 * 3];

    private readonly Cluster[] clusterBuffer = new Cluster[KMeans.ClusterCount];
    private readonly double[] scoreBuffer = new double[KMeans.ClusterCount];

    public byte[] Image => imgBuffer;
    public Cluster[] Clusters => clusterBuffer;
    public double[] Score => scoreBuffer;

    public void Compute(int width)
    {
        // cover: BGR888 128x128 or 96x96
        var dataCount = width * width * 3;
        if (imgBuffer.Length < dataCount)
            throw new ArgumentException("Invalid image size arg.");
        GaussianBlur.Compute(imgBuffer, tempBuffer, width);
        Lab.Bgr2Lab(imgBuffer.AsSpan(0, dataCount), labBuffer.AsSpan(0, dataCount));
        KMeans.Compute(labBuffer.AsSpan(0, dataCount), tempBuffer, clusterBuffer);
        ColorSelector.Sort(clusterBuffer, scoreBuffer, width * width);
    }
}
