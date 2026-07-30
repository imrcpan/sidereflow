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

foreach (var coverPath in coverPaths)
{
    using var mat = Cv2.ImRead(coverPath);
    using var analysisImage = new Mat();
    Cv2.Resize(mat, analysisImage, new Size(analysisWidth, analysisWidth));

    Marshal.Copy(
        analysisImage.Data,
        colorExtractor.Image,
        0,
        analysisWidth * analysisWidth * 3);
    colorExtractor.Compute(analysisWidth);

    int count = colorExtractor.Clusters.Length;

    // 一列能放几个色块
    int rows = 720 / n;

    // 需要多少列
    int cols = (count + rows - 1) / rows;

    // 色块区域宽度
    int paletteWidth = cols * n;

    // 最终画布
    using var output = new Mat(720, 720 + paletteWidth, MatType.CV_8UC3, Scalar.White);

    // 左侧放图片
    using (var resized = new Mat())
    {
        Cv2.Resize(mat, resized, new Size(720, 720));

        using var roi = new Mat(output, new Rect(0, 0, 720, 720));
        resized.CopyTo(roi);
    }

    // 右侧绘制色块（先上后下，再左到右）
    for (int i = 0; i < count; i++)
    {
        int col = i / rows;
        int row = i % rows;

        int x = 720 + col * n;
        int y = row * n;

        var (b, g, r) = colorExtractor.Clusters[i].ToBgr888();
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
