using OpenCvSharp;

var mat = Cv2.ImRead("./Covers/1.jpg");

int n = 80;
int count = 24;

// 一列能放几个色块
int rows = 720 / n;

// 需要多少列
int cols = (count + rows - 1) / rows;

// 色块区域宽度
int paletteWidth = cols * n;

// 最终画布
var output = new Mat(720, 720 + paletteWidth, MatType.CV_8UC3, Scalar.White);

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

    var color = new Scalar(
        Random.Shared.Next(256),
        Random.Shared.Next(256),
        Random.Shared.Next(256));

    Cv2.Rectangle(
        output,
        new Rect(x, y, n, n),
        color,
        thickness: -1);
}

Cv2.ImWrite("./demo.jpg", output);