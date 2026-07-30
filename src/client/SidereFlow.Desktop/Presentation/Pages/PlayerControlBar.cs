using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Core;
using SidereFlow.Desktop.Localization;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Desktop.Store;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PlayerControlBarView : UserControl
{
    private PlayerControlBarViewModel model;

    public PlayerControlBarView()
    {
        InitializeComponent();
        model = new PlayerControlBarViewModel();
        DataContext = model;
        Service.Instance.Event.PlayProgressUpdateCallbacks
            [nameof(PlayerControlBarView)] = OnBackendProgressUpdate;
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
        UpdateProgress(sender, e);
        e.Pointer.Capture((Control)sender!);
    }

    public void OnProgressPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!dragging)
            return;
        model.ProgressLineHeightSetBold();
        UpdateProgress(sender, e);
    }

    public void OnProgressPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        Service.Instance.Event.SeekByPercent(model.DisplayProgress);
        dragging = false;
        model.ProgressLineHeightReset();
        e.Pointer.Capture(null);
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
        model.DisplayCurrentTime = SFCore.GetProgressTimeStr(current);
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
        UpdateVolume(sender, e);
        e.Pointer.Capture((Control)sender!);
    }

    public void OnVolumePointerMoved(object? sender, PointerEventArgs e)
    {
        if (!volumeDragging)
            return;
        UpdateVolume(sender, e);
    }

    public void OnVolumePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        volumeDragging = false;
        e.Pointer.Capture(null);
    }

    private void UpdateVolume(object? sender, PointerEventArgs e)
    {
        if (sender is not Control control)
            return;
        var point = e.GetPosition(control);
        var percent = 1 - point.Y / control.Bounds.Height;
        percent = Math.Round(percent, 2, MidpointRounding.AwayFromZero);
        model.SetVolumeValue((int)(percent * 100));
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
    [ObservableProperty] private string displayCurrentTime = SFCore.ProgressZeroTimeStr;
    [ObservableProperty] private string displayTotalTime = SFCore.ProgressZeroTimeStr;

    public static StateStore StateStore { get; } = Service.Instance.StateStore;

    public void TogglePlay()
    {
        Service.Instance.Event.PlayerTogglePlay();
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
        => Service.Instance.Event.ToggleShowLyrics();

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

    public void SetVolumeValue(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        VolumePercentValue = percent;
        VolumePercentDisplayText = $"{percent}";
        Service.Instance.Core.SetVolumeScaling((double)percent / 100);
    }

    [ObservableProperty] private bool isPlayCircle = true;
    [ObservableProperty] private bool isPlayCircleSingle = false;
    [ObservableProperty] private bool isPlayCircleShuffle = false;

    public void PlaylistPlaymodeSwitch()
    {
        if (IsPlayCircle)
        {
            IsPlayCircle = false;
            IsPlayCircleSingle = true;
            return;
        }
        if (IsPlayCircleSingle)
        {
            IsPlayCircleSingle = false;
            IsPlayCircleShuffle = true;
            return;
        }
        if (IsPlayCircleShuffle)
        {
            IsPlayCircleShuffle = false;
            IsPlayCircle = true;
            return;
        }
    }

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
    
    public string I18nSpectrumViewer { get; } = i18nService.Get(
        I18n.SpectrumViewer);
}
