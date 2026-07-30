namespace SidereFlow.ConsoleDev;

public class ThemeColorExtractor
{
    private readonly byte[] byteBuffer = new byte[128 * 128 * 3];
    private readonly float[] floatBuffer = new float[128 * 128 * 3];

    public void Compute(byte[] cover, int width)
    {
        // cover: BGR888 128x128 or 96x96
        if (cover.Length != width * width * 3)
            throw new ArgumentException($"Cover size does not match width.");
        GaussianBlur(cover, byteBuffer, width);
        Bgr2Lab(cover, floatBuffer);
        KMeans(floatBuffer, width);
        ComputeCluster();
        ColorFilter();
        Score();
        DeltaEFilter();
        Normalize();
    }

  

   
    private static void KMeans(float[] lab, int width)
    {
    }

    private static void ComputeCluster()
    {
    }

    private static void ColorFilter()
    {
    }

    private static void Score()
    {
    }

    private static void DeltaEFilter()
    {
    }

    private static void Normalize()
    {
    }
}
