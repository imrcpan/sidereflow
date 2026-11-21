using Avalonia;
using Avalonia.Media.Imaging;
using SidereFlow.Colorful.ColorAnalyzer;
using SidereFlow.Infra.Performance;

namespace SidereFlow.Colorful;

public class BitmapColorExtractor
{
    private readonly ColorExtractor colorExtractor = new();

    private readonly PerfItem perfCompute = PerfMeasurer.Get(
        "SidereFlow.Colorful.BitmapColorExtractor.Compute");

    public unsafe void Compute(Bitmap bitmap, out string color1, out string color2)
    {
        perfCompute.Start();
        var scaled = bitmap.CreateScaledBitmap(
            new PixelSize(128, 128),
            BitmapInterpolationMode.LowQuality);
        fixed (byte* p = colorExtractor.imgBuffer)
        {
            scaled.CopyPixels(
                new PixelRect(0, 0, 128, 128),
                (IntPtr)p,
                colorExtractor.imgBuffer.Length,
                128 * 4);
        }
        ColorSpace.Bgr8888toBgr888(colorExtractor.imgBuffer, 128 * 128);
        colorExtractor.Compute(128);
        color1 = colorExtractor.clusterBuffer[0].ToHexStr();
        color2 = colorExtractor.clusterBuffer[1].ToHexStr();
        scaled.Dispose();
        perfCompute.End();
    }
}
