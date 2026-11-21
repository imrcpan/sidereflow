using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;
using SidereFlow.Playback.Decode;
using SkiaSharp;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PlayerViewVideo : DisposableUserControl
{
    public PlayerViewVideo()
    {
        InitializeComponent();
        var model = new PlayerViewVideoViewModel();
        DataContext = model;
    }

    public override void Dispose()
    {
        _ = VideoView.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}

public class VideoFrameDraw : ICustomDrawOperation
{
    public Rect Bounds { get; }

    private readonly DisplaySKImage image;

    public VideoFrameDraw(Rect bound, DisplaySKImage image)
    {
        Bounds = bound;
        this.image = image;
        image.AddRef();
    }

    private static readonly PerfItem perfFrameDraw = PerfMeasurer.Get(
        "SidereFlow.Desktop.VideoRender.FrameDraw");

    private static readonly RealTimeFPS perfRenderTaskFPS = PerfMeasurer.RealTimeFPS(
        "SidereFlow.Desktop.VideoRender.FrameDraw.FPS");

    public void Render(ImmediateDrawingContext context)
    {
        var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();

        if (leaseFeature == null)
            return;

        perfFrameDraw.Start();

        using var lease = leaseFeature.Lease();

        image.PixelsLock?.Enter();
        lease.SkCanvas.DrawImage(
            image.Image,
            Bounds.ToSKRect(),
            new SKSamplingOptions(SKFilterMode.Linear),
            new SKPaint());
        image.PixelsLock?.Exit();

        perfFrameDraw.End();
        perfRenderTaskFPS.Record();
    }

    public bool Equals(ICustomDrawOperation? other)
        => false;

    public void Dispose()
    {
        image.Release();
        GC.SuppressFinalize(this);
    }

    public bool HitTest(Point p)
    {
        return false;
    }
}

public class DisplaySKImage(
    SKImage image,
    SKBitmap? bitmap,
    GRBackendTexture? texture,
    bool enablePixelsLock = false)
{
    public SKImage Image = image;
    public readonly SKBitmap? Bitmap = bitmap;
    public readonly GRBackendTexture? Texture = texture;
    public readonly Lock? PixelsLock = enablePixelsLock ? new Lock() : null;

    private int refCount = 1;

    public void AddRef()
    {
        Interlocked.Increment(ref refCount);
    }

    public void Release()
    {
        if (Interlocked.Decrement(ref refCount) <= 0)
        {
            Image.Dispose();
            Bitmap?.Dispose();
            Texture?.Dispose();
        }
    }

    public bool Released => Volatile.Read(ref refCount) <= 0;
}

public class VideoRender : Control, IAsyncDisposable
{
    private static readonly Logger logger = Logger.GetDefault();

    private DisplaySKImage? displayImage = null;
    private readonly Lock displayImageLock = new();
    private volatile bool _isVisible = false;

    public VideoRender()
    {
        _ = Service.Instance.PlayerCore.SetVideoFrameRenderAsync(LoadFrame);
    }

    private readonly PerfItem perfLoadFrame = PerfMeasurer.Get(
        "SidereFlow.Desktop.VideoRender.LoadFrame");

    private void LoadFrame(FFmpegRgb888x frame)
    {
        perfLoadFrame.Start();
        if (!LoadCPU(frame))
            return;
        perfLoadFrame.End();
        Dispatcher.UIThread.Post(InvalidateVisual);
    }

    private unsafe bool LoadCPU(FFmpegRgb888x frame)
    {
        var ptr = frame.ptr;

        DisplaySKImage display;
        SKBitmap bitmap;
        lock (displayImageLock)
        {
            if (!_isVisible)
                return false;
            var info = new SKImageInfo(
                ptr->width,
                ptr->height,
                SKColorType.Rgb888x,
                SKAlphaType.Opaque);
            if (displayImage == null ||
                displayImage.Released ||
                displayImage.Bitmap == null ||
                displayImage.Image.Width != ptr->width ||
                displayImage.Image.Height != ptr->height)
            {
                displayImage?.Release();
                bitmap = new SKBitmap(info);
                var image = SKImage.FromPixels(
                    info,
                    bitmap.GetPixels(),
                    bitmap.RowBytes
                );
                displayImage = new DisplaySKImage(image, bitmap, null);
            }
            else
            {
                bitmap = displayImage.Bitmap;
                displayImage.Image = SKImage.FromPixels(
                    info,
                    displayImage.Bitmap.GetPixels(),
                    displayImage.Bitmap.RowBytes
                );
            }
            display = displayImage;
            display.AddRef();
        }

        display.PixelsLock?.Enter();
        var srcStride = ptr->linesize[0];
        var destStride = bitmap.RowBytes;
        var srcPtr = ptr->data[0];
        var destPtr = (byte*)bitmap.GetPixels().ToPointer();
        if (srcStride == destStride)
        {
            var bytes = (nuint)(srcStride * ptr->height);
            Buffer.MemoryCopy(srcPtr, destPtr, bytes, bytes);
        }
        else
        {
            var rowBytes = ptr->width * 4;
            for (var y = 0; y < ptr->height; y++)
            {
                Buffer.MemoryCopy(
                    srcPtr, destPtr,
                    destStride, rowBytes);
                srcPtr += srcStride;
                destPtr += destStride;
            }
        }
        display.PixelsLock?.Exit();

        display.Release();
        return true;
    }

    private unsafe bool LoadGPU(FFmpegRgb888x frame)
    {
        // TODO
        throw new NotImplementedException();
    }

    private readonly PerfItem perfFrameDrawCommit = PerfMeasurer.Get(
        "SidereFlow.Desktop.VideoRender.CommitDraw");

    public override void Render(DrawingContext context)
    {
        perfFrameDrawCommit.Start();
        DisplaySKImage image;
        lock (displayImageLock)
        {
            if (!_isVisible)
                return;
            if (displayImage == null || displayImage.Released)
                return;
            image = displayImage;
            image.AddRef();
        }
        try
        {
            var imageWidth = image.Image.Width;
            var imageHeight = image.Image.Height;
            var boundsWidth = Bounds.Size.Width;
            var boundsHeight = Bounds.Size.Height;
            var scale = Math.Min(
                boundsWidth / imageWidth,
                boundsHeight / imageHeight
            );
            var renderWidth = imageWidth * scale;
            var renderHeight = imageHeight * scale;
            var x = (boundsWidth - renderWidth) / 2.0;
            var y = (boundsHeight - renderHeight) / 2.0;
            if (Math.Abs(x) < 1e-10)
                x = 0;
            if (Math.Abs(y) < 1e-10)
                y = 0;
            if (Math.Abs(renderWidth - boundsWidth) < 1e-10)
            {
                x = 0;
                renderWidth = boundsWidth;
            }
            if (Math.Abs(renderHeight - boundsHeight) < 1e-10)
            {
                y = 0;
                renderHeight = boundsHeight;
            }
            var rect = new Rect(x, y, renderWidth, renderHeight);
            if (rect.X < 0 ||
                rect.Y < 0 ||
                rect.Right > boundsWidth ||
                rect.Bottom > boundsHeight)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rect),
                    "VideoFrameDraw bounds exceed the available Bounds."
                    + $" (x={rect.X}, y={rect.Y}, right={rect.Right}, bottom={rect.Bottom}, "
                    + $"boundsWidth={boundsWidth}, boundsHeight={boundsHeight})"
                );
            }
            context.Custom(new VideoFrameDraw(rect, image));
            perfFrameDrawCommit.End();
        }
        finally
        {
            image.Release();
        }
    }

    private void IsVisibleUpdate(bool newValue)
    {
        lock (displayImageLock)
        {
            var oldValue = _isVisible;
            _isVisible = newValue;
            if (oldValue && !newValue)
            {
                displayImage?.Release();
                displayImage = null;
            }
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsVisibleProperty)
        {
            IsVisibleUpdate(change.NewValue is true);
        }
    }

    protected override void OnAttachedToVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        IsVisibleUpdate(IsVisible);
    }

    protected override void OnDetachedFromVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        IsVisibleUpdate(false);
    }

    public async ValueTask DisposeAsync()
    {
        await Service.Instance.PlayerCore.SetVideoFrameRenderAsync(null);
        IsVisibleUpdate(false);
        GC.SuppressFinalize(this);
    }
}

public class PlayerViewVideoViewModel : ViewModelBase
{
}
