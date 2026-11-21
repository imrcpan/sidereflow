using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Player;
using SidereFlow.Desktop.Localization;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Desktop.Services;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Presentation.Pages;

public enum Playmode
{
    Circle,
    SingleCircle,
    Shuffle,
}

public partial class PlayerControlBarView : UserControl
{
    private static readonly Logger logger = Logger.GetDefault();
    private PlayerControlBarViewModel model;

    public PlayerControlBarView()
    {
        InitializeComponent();
        model = new PlayerControlBarViewModel();
        DataContext = model;

        Service.Instance.Event.OnPlayProgressUpdate.SetCallback(
            key: nameof(PlayerControlBarView),
            callback: OnBackendProgressUpdate,
            uiThread: true);

        Service.Instance.BackgroundStore.OnImmersiveTransparentUpdate.SetCallback(
            key: nameof(PlayerControlBarView),
            callback: model.OnPlayerTransparentChanged,
            uiThread: true);

        Service.Instance.BackgroundStore.OnDisplayModeUpdate.SetCallback(
            key: nameof(PlayerControlBarView),
            callback: model.OnModeUpdate,
            uiThread: true);
    }

    private bool dragging;

    private void OnBackendProgressUpdate()
    {
        if (dragging)
            return;
        model.DisplayProgress = Service.Instance.StateStore.PlayerProgressPercent;
        model.DisplayCurrentTime = Service.Instance.StateStore.PlayerCurrentTime;
        model.DisplayTotalTime = Service.Instance.StateStore.PlayerTotalTime;
    }

    public void OnProgressPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        dragging = true;
        model.ProgressLineHeightSetBold();
        SafeInvoke(nameof(OnProgressPointerPressed),
            () => UpdateProgress(sender, e));
        e.Pointer.Capture((Control)sender!);
    }

    public void OnProgressPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!dragging)
            return;
        model.ProgressLineHeightSetBold();
        SafeInvoke(nameof(OnProgressPointerMoved),
            () => UpdateProgress(sender, e));
    }

    public async void OnProgressPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        dragging = false;
        model.ProgressLineHeightReset();
        e.Pointer.Capture(null);
        await SafeInvokeAsync(nameof(OnProgressPointerReleased),
            () => Service.Instance.Event.SeekByPercentAsync(model.DisplayProgress));
    }

    private async Task SafeInvokeAsync(string name, Func<Task> action)
    {
        try
        {
            await action.Invoke();
        }
        catch (Exception ex)
        {
            logger.Error($"PlayerControlBar Error at {name}: {ex}");
        }
    }

    private void SafeInvoke(string name, Action action)
    {
        try
        {
            action.Invoke();
        }
        catch (Exception ex)
        {
            logger.Error($"PlayerControlBar Error at {name}: {ex}");
        }
    }

    private void UpdateProgress(object? sender, PointerEventArgs e)
    {
        if (sender is not Control control)
            return;
        var point = e.GetPosition(control);
        var percent = point.X / control.Bounds.Width;
        model.DisplayProgress = Math.Clamp(
            percent, 0, 1);
        var total = Service.Instance.StateStore.PlayerTotalTimeValue;
        if (total == TimeSpan.Zero)
            return;
        var current = total * percent;
        model.DisplayCurrentTime = PlayerCore.GetProgressTimeStr(current);
    }

    public void OnProgressPointerEntered(object? sender, PointerEventArgs e)
    {
        model.ProgressLineHeightSetBold();
    }

    public void OnProgressPointerExited(object? sender, PointerEventArgs e)
    {
        model.ProgressLineHeightReset();
    }

    private bool volumeDragging = false;

    public void OnVolumePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        volumeDragging = true;
        e.Pointer.Capture((Control)sender!);
        UpdateVolumeAsync(sender, e);
    }

    public void OnVolumePointerMoved(object? sender, PointerEventArgs e)
    {
        if (!volumeDragging)
            return;
        UpdateVolumeAsync(sender, e);
    }

    public void OnVolumePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        volumeDragging = false;
        e.Pointer.Capture(null);
    }

    private Task UpdateVolumeAsync(object? sender, PointerEventArgs e)
    {
        if (sender is not Control control)
            return Task.CompletedTask;
        var point = e.GetPosition(control);
        var percent = 1 - point.Y / control.Bounds.Height;
        percent = Math.Round(percent, 2, MidpointRounding.AwayFromZero);
        return model.SetVolumeValueAsync((int)(percent * 100));
    }
}

public partial class PlayerControlBarViewModel : ViewModelBase
{
    private const int progressTopMargin = 4;
    private const int progressLineHeightNormal = 4;
    private const int progressLineHeightBold = 6;
    private const int progressFullHeight = 16;
    private const int btnSize = 42;
    private const int btnBottomMargin = 6;

    private const int totalHeight =
        progressTopMargin + progressFullHeight +
        btnSize + btnBottomMargin;

    public static int TotalHeight => totalHeight;

    public int BtnSize { get; set; } = btnSize;
    public Thickness BtnMargin { get; set; } = new(0, 0, 0, btnBottomMargin);

    public int ProgressFullHeight { get; set; } = progressFullHeight;
    [ObservableProperty] private int progressLineHeight = progressLineHeightNormal;

    public Thickness ProgressMargin { get; set; } =
        new(0, progressTopMargin, 0, 0);

    [ObservableProperty] private double displayProgress = 0.42;
    [ObservableProperty] private string displayCurrentTime = PlayerCore.ProgressZeroTimeStr;
    [ObservableProperty] private string displayTotalTime = PlayerCore.ProgressZeroTimeStr;

    public static StateStore StateStore { get; } = Service.Instance.StateStore;

    public Task TogglePlayAsync()
    {
        return Service.Instance.Event.PlayerTogglePlayAsync();
    }

    public void ProgressLineHeightSetBold()
    {
        ProgressLineHeight = progressLineHeightBold;
    }

    public void ProgressLineHeightReset()
    {
        ProgressLineHeight = progressLineHeightNormal;
    }

    public void ToggleShowPlaylist()
        => Service.Instance.Event.ToggleShowPlaylist();

    public void ToggleShowLyrics()
    {
        if (Win.Lyrics.IsShow)
            Win.Lyrics.Hide();
        else
            Win.Lyrics.Open();
    }

    [ObservableProperty] private bool volumePopupOpen = false;

    public void OnVolumeClick()
    {
        // Focus may transfer to root.
        // So force fresh is necessary.
        VolumePopupOpen = false;
        VolumePopupOpen = true;
    }

    [ObservableProperty] private int volumePercentValue = 100;
    [ObservableProperty] private string volumePercentDisplayText = "100";

    public async Task SetVolumeValueAsync(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        VolumePercentValue = percent;
        VolumePercentDisplayText = $"{percent}";
        await Service.Instance.PlayerCore.SetVolumeScalingAsync((double)percent / 100);
    }

    [ObservableProperty] private string playmodeText = i18nService.Get(
        I18n.Playmode_Circle);

    [ObservableProperty] private bool isPlaymodeCircle = true;
    [ObservableProperty] private bool isPlaymodeSingleCircle = false;
    [ObservableProperty] private bool isPlaymodeShuffle = false;

    public void PlaymodeSwitch()
    {
        StateStore.Playmode = StateStore.Playmode switch
        {
            Playmode.Circle => Playmode.SingleCircle,
            Playmode.SingleCircle => Playmode.Shuffle,
            Playmode.Shuffle => Playmode.Circle,
            _ => throw new NotSupportedException(),
        };
        PlaymodeText = StateStore.Playmode switch
        {
            Playmode.Circle => i18nService.Get(
                I18n.Playmode_Circle),
            Playmode.SingleCircle => i18nService.Get(
                I18n.Playmode_SingleCircle),
            Playmode.Shuffle => i18nService.Get(
                I18n.Playmode_Shuffle),
            _ => throw new NotSupportedException(),
        };
        IsPlaymodeCircle = StateStore.Playmode == Playmode.Circle;
        IsPlaymodeSingleCircle = StateStore.Playmode == Playmode.SingleCircle;
        IsPlaymodeShuffle = StateStore.Playmode == Playmode.Shuffle;
    }

    public static BackgroundStore Background { get; } = Service.Instance.BackgroundStore;

    [ObservableProperty] private bool selectedThemeSimpleDark = true;
    [ObservableProperty] private bool selectedThemeSimpleColorful = true;

    public void ToggleWinSpectrumViewer()
    {
        Service.Instance.Event.WinSpectrumViewerToggle();
    }

    private static readonly I18nService i18nService = Service.Instance.I18n;

    public string I18nStyleSimple { get; } = i18nService.Get(
        I18n.Settings_General_Basic_PlayerStyle_Simple);

    public string I18nStyleColorful { get; } = i18nService.Get(
        I18n.Settings_General_Basic_PlayerStyle_Colorful);

    public string I18nStyleColorfulVivid { get; } = i18nService.Get(
        I18n.Settings_General_Basic_PlayerStyle_ColorfulVivid);

    public string I18nStyleGrey { get; } = i18nService.Get(
        I18n.Settings_General_Basic_PlayerStyle_Grey);

    public string I18nSpectrumViewer { get; } = i18nService.Get(
        I18n.SpectrumViewer);

    [ObservableProperty] private bool isStyleSimple = true;
    [ObservableProperty] private bool isStyleColorful = false;
    [ObservableProperty] private bool isStyleColorfulVivid = false;
    [ObservableProperty] private bool isStyleGrey = false;

    public void OnModeUpdate()
    {
        IsStyleSimple = Background.Mode == BgDisplayMode.Simple;
        IsStyleColorful = Background.Mode == BgDisplayMode.ThemeColorful;
        IsStyleColorfulVivid = Background.Mode == BgDisplayMode.ThemeColorfulVivid;
        IsStyleGrey = Background.Mode == BgDisplayMode.SingleColorful;
    }

    public void StyleSelectSimple()
    {
        Background.SetMode(BgDisplayMode.Simple);
    }

    public void StyleSelectColorfulVivid()
    {
        Background.SetMode(BgDisplayMode.ThemeColorfulVivid);
    }

    public void StyleSelectColorful()
    {
        Background.SetMode(BgDisplayMode.ThemeColorful);
    }

    private static readonly ImmutableSolidColorBrush bgColorGrey =
        new(Color.Parse("#2f3231"));

    public void StyleSelectGrey()
    {
        Background.SetSingleColor(bgColorGrey);
        Background.SetMode(BgDisplayMode.SingleColorful);
    }

    [ObservableProperty] private IBrush bgColor = bgColorNormal;

    private static readonly ImmutableSolidColorBrush bgColorNormal =
        new(Color.Parse("#1c1c1c"));

    public void OnPlayerTransparentChanged()
    {
        if (Background.ImmersiveTransparent)
            BgColor = Brushes.Transparent;
        else
            BgColor = bgColorNormal;
    }

    public void PlayerGoBack()
    {
        Service.Instance.Event.PlaylistGoBack.Action();
    }

    public void PlayerGoNext()
    {
        Service.Instance.Event.PlaylistGoNext.Action();
    }
}
