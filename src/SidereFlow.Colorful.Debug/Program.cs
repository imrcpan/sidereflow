using OpenCvSharp;
using SidereFlow.Colorful;
using System.Runtime.InteropServices;

const string coverDirectory = "./Covers";
const string demoDirectory = "./demo";
const int analysisWidth = 128;
const int n = 80;

if (Directory.Exists(demoDirectory))
    Directory.Delete(demoDirectory, recursive: true);
Directory.CreateDirectory(demoDirectory);

var colorExtractor = new ColorExtractor();
var coverPaths = Directory.GetFiles(coverDirectory, "*.jpg");
Array.Sort(coverPaths, StringComparer.Ordinal);
var coverPaths2 = Directory.GetFiles(coverDirectory, "*.png");
Array.Sort(coverPaths2, StringComparer.Ordinal);

foreach (var coverPath in coverPaths.Concat(coverPaths2))
{
    using var mat = Cv2.ImRead(coverPath);
    using var analysisImage = new Mat();
    Cv2.Resize(mat, analysisImage, new Size(analysisWidth, analysisWidth));

    Marshal.Copy(
        analysisImage.Data,
        colorExtractor.imgBuffer,
        0,
        analysisWidth * analysisWidth * 3);
    colorExtractor.Compute(analysisWidth);

    int count = colorExtractor.clusterBuffer.Length;

    int rows = 720 / n;

    int cols = (count + rows - 1) / rows;

    int paletteWidth = cols * n;

    using var output = new Mat(720, 720 + paletteWidth, MatType.CV_8UC3, Scalar.White);

    using (var resized = new Mat())
    {
        Cv2.Resize(mat, resized, new Size(720, 720));

        using var roi = new Mat(output, new Rect(0, 0, 720, 720));
        resized.CopyTo(roi);
    }

    for (int i = 0; i < count; i++)
    {
        int col = i / rows;
        int row = i % rows;

        int x = 720 + col * n;
        int y = row * n;

        var (b, g, r) = colorExtractor.clusterBuffer[i].ToBgr888();
        var color = new Scalar(b, g, r);

        Cv2.Rectangle(
            output,
            new Rect(x, y, n, n),
            color,
            thickness: -1);
    }

    var coverName = Path.GetFileNameWithoutExtension(coverPath);
    Cv2.ImWrite(Path.Combine(demoDirectory, $"demo_{coverName}.jpg"), output);
}
