using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Effects.Components;
using SidereFlow.Infra.Performance;
using SkiaSharp;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class SpectrumViewer : UserControl
{
    public SpectrumViewer()
    {
        InitializeComponent();
        DataContext = new SpectrumViewerViewModel();
    }
}

public class SpectrumDraw(Rect bound, SKBitmap bitmap) : ICustomDrawOperation
{
    public Rect Bounds { get; } = bound;

    public void Render(ImmediateDrawingContext context)
    {
        var leaseFeature =
            context.TryGetFeature<ISkiaSharpApiLeaseFeature>();

        if (leaseFeature == null)
            return;

        using var lease = leaseFeature.Lease();

        lease.SkCanvas.DrawBitmap(
            bitmap,
            Bounds.ToSKRect(),
            new SKSamplingOptions(SKFilterMode.Linear),
            new SKPaint());
    }

    public bool Equals(ICustomDrawOperation? other)
        => false;

    public void Dispose()
    {
    }

    public bool HitTest(Point p)
    {
        return false;
    }
}

public class SpectrumRender : Control
{
    public SpectrumRender()
    {
        Task.Run(RenderTask);
    }

    private const int width = Spectrum.fftFreqCount;
    private const int height = Spectrum.fftMaxSampleStorage;

    private SKBitmap? _bitmap = null;
    private readonly Lock bitmapLock = new();

    private void BitmapRelease()
    {
        SKBitmap old;
        lock (bitmapLock)
        {
            if (_bitmap == null)
                return;
            old = _bitmap;
            _bitmap = null;
        }
        old.Dispose();
    }

    private SKBitmap? GetBitmap()
    {
        lock (bitmapLock)
        {
            if (_bitmap != null)
                return _bitmap;
            if (!isVisible)
                return null;
            _bitmap = new SKBitmap(
                width,
                height,
                SKColorType.Bgra8888,
                SKAlphaType.Opaque);
            return _bitmap;
        }
    }

    private void RenderTask()
    {
        while (true)
        {
            if (isVisible)
            {
                CopyImage();
                Dispatcher.UIThread.Post(InvalidateVisual);
            }
            Thread.Sleep(15);
        }
    }

    private readonly PerfItem perfRender = PerfMeasurer.Get(
        "SidereFlow.Desktop.SpectrumRender.Render");

    private readonly PerfItem perfCopyImage = PerfMeasurer.Get(
        "SidereFlow.Desktop.SpectrumRender.CopyImage");

    public override void Render(DrawingContext context)
    {
        var bitmap = GetBitmap();
        if (bitmap == null)
            return;
        perfRender.Start();
        context.Custom(
            new SpectrumDraw(
                new Rect(Bounds.Size),
                bitmap));
        perfRender.End();
    }

    private unsafe void CopyImage()
    {
        var bitmap = GetBitmap();
        if (bitmap == null)
            return;
        Service.Instance.PlayerCore.AudioEffectManager?.SpectrumOpen();
        var spectrum = Service.Instance.PlayerCore.AudioEffectManager?.Spectrum;
        if (spectrum == null)
            return;
        perfCopyImage.Start();
        var pixels = bitmap.GetPixels();
        lock (spectrum.ImgBgra8888Lock)
        {
            spectrum.ImgBgra8888.CopyTo(new Span<byte>(
                (void*)pixels,
                spectrum.ImgBgra8888.Length));
        }
        perfCopyImage.End();
    }

    private bool isVisible = false;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsVisibleProperty)
        {
            isVisible = change.NewValue is true;
        }
    }

    protected override void OnAttachedToVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        isVisible = IsVisible;
    }

    protected override void OnDetachedFromVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        isVisible = false;
        BitmapRelease();
        Service.Instance.PlayerCore.AudioEffectManager?.SpectrumDispose();
    }
}

public class SpectrumViewerViewModel : ViewModelBase
{
}
