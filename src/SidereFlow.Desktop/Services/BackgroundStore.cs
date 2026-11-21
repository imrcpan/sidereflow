using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Colorful;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Services;

public enum BgDisplayMode
{
    Simple,
    ThemeColorful,
    ThemeColorfulVivid,
    SingleColorful,
}

public partial class BackgroundStore(
    StateStore stateStore,
    Event eventService) : ObservableObject
{
    private static readonly Logger logger = Logger.GetDefault();

    public void Init()
    {
        eventService.ChosenMediaCoverUpdate.SetCallback(
            key: nameof(BackgroundStore),
            callback: AutoFresh,
            uiThread: true);
    }

    [ObservableProperty] private IBrush bgColor = Brushes.Transparent;
    [ObservableProperty] private IBrush bgMaskColor = Brushes.Transparent;

    private BgDisplayMode mode = BgDisplayMode.Simple;
    private readonly BitmapColorExtractor bitmapColorExtractor = new();
    private bool immersiveTransparent = false;

    public BgDisplayMode Mode => mode;
    public bool ImmersiveTransparent => immersiveTransparent;

    private IBrush bgSingleColor = Brushes.Transparent;
    private string bgThemeColor1 = "#FF5722";
    private string bgThemeColor2 = "#FFEB3B";

    private static readonly ImmutableSolidColorBrush bgMaskVivid =
        new(Color.Parse("#80404040"));

    private static readonly ImmutableSolidColorBrush bgMaskNormal =
        new(Color.Parse("#B0404040"));

    private void ComputeCoverTheme()
    {
        var bitmap = stateStore.ChosenMediaCoverExist
            ? stateStore.ChosenMediaCover
            : stateStore.RandomCover;
        if (bitmap == null)
            throw new NullReferenceException("Bitmap should not be null here.");
        bitmapColorExtractor.Compute(bitmap, out var themeColor1, out var themeColor2);
        bgThemeColor1 = themeColor1;
        bgThemeColor2 = themeColor2;
    }

    public void SetSingleColor(IBrush color)
    {
        bgSingleColor = color;
    }

    public EventAction OnDisplayModeUpdate { get; } = new(
        nameof(OnDisplayModeUpdate), beforeCallbacks: null);

    public void SetMode(BgDisplayMode newMode)
    {
        eventService.SetRandomCover();
        mode = newMode;
        OnDisplayModeUpdate.Action();
        AutoFresh();
    }

    public EventAction OnImmersiveTransparentUpdate { get; } = new(
        nameof(OnImmersiveTransparentUpdate), beforeCallbacks: null);

    private void AutoFresh()
    {
        if (stateStore.ChosenMediaItem != null &&
            stateStore.ChosenMediaItem.IsVideo)
            BgFresh(BgDisplayMode.Simple);
        else
            BgFresh();
    }

    private void BgFresh(BgDisplayMode? useMode = null)
    {
        var _mode = useMode ?? mode;
        immersiveTransparent = _mode != BgDisplayMode.Simple;
        OnImmersiveTransparentUpdate.Action();
        BgMaskFresh(_mode);
        if (_mode == BgDisplayMode.Simple)
        {
            BgColor = Brushes.Transparent;
        }
        else if (_mode == BgDisplayMode.ThemeColorful ||
                 _mode == BgDisplayMode.ThemeColorfulVivid)
        {
            ComputeCoverTheme();
            BgColor = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse(bgThemeColor1), 0),
                    new GradientStop(Color.Parse(bgThemeColor2), 1)
                }
            };
        }
        else if (_mode == BgDisplayMode.SingleColorful)
        {
            BgColor = bgSingleColor;
        }
    }

    private void BgMaskFresh(BgDisplayMode? useMode = null)
    {
        var _mode = useMode ?? mode;
        if (_mode == BgDisplayMode.Simple)
        {
            BgMaskColor = Brushes.Transparent;
        }
        else if (_mode == BgDisplayMode.ThemeColorful)
        {
            BgMaskColor = bgMaskNormal;
        }
        else if (_mode == BgDisplayMode.ThemeColorfulVivid)
        {
            BgMaskColor = bgMaskVivid;
        }
        else if (_mode == BgDisplayMode.SingleColorful)
        {
            BgColor = bgSingleColor;
            BgMaskColor = Brushes.Transparent;
        }
    }
}
