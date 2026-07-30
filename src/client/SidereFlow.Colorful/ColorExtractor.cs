using SidereFlow.Colorful.ColorAnalyzer;

namespace SidereFlow.Colorful;

public class ColorExtractor
{
    public readonly byte[] imgBuffer = new byte[128 * 128 * 3];
    private readonly byte[] byteBuffer = new byte[128 * 128 * 3];
    private readonly float[] floatBuffer = new float[128 * 128 * 3];

    public void Compute(int width)
    {
        // cover: BGR888 128x128 or 96x96
        if (imgBuffer.Length < width * width * 3)
            throw new ArgumentException($"Invalid image size arg.");
        GaussianBlur.Compute(imgBuffer, byteBuffer, width);
        Bgr2Lab.Compute(imgBuffer, floatBuffer);
        KMeans.Compute();
        // ComputeCluster();
        // ColorFilter();
        // Score();
        // DeltaEFilter();
        // Normalize();
    }
}
