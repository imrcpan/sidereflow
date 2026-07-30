using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Localization;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Pages;
using SidereFlow.Desktop.Store;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinMain : Window
{
    private readonly WinMainViewModel model;
    private readonly Grid? root;

    public WinMain()
    {
        InitializeComponent();

        model = new WinMainViewModel();
        DataContext = model;

        root = this.FindControl<Grid>("Root");

        AddHandler(
            PointerPressedEvent,
            OnPointerPressed,
            RoutingStrategies.Tunnel);
        SizeChanged += OnSizeChanged;
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var callbacks = Service.Instance.Event.WinMainResizeCallbacks;
        foreach (var (key, callback) in callbacks)
        {
            try
            {
                callback?.Invoke();
            }
            catch (Exception ex)
            {
                Service.Instance.Logger.Error(
                    $"WinMainResizeCallbacks Error at <{key}>: {ex.Message}");
            }
        }
    }

    protected void OnTitleBarPointerPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2)
        {
            Win.Main.ToggleMaximize();
            e.Handled = true;
            return;
        }

        BeginMoveDrag(e);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var source = e.Source as Control;
        if (source?.GetSelfAndVisualAncestors().OfType<TextBox>().Any() == true)
            return;
        root?.Focus();
    }
}

public partial class WinMainViewModel : ViewModelBase
{
    public static StateStore StateStore { get; } = Service.Instance.StateStore;

    public void OnWinMinimize()
    {
        Win.Main.Minimize();
    }

    public void OnWinMaximize()
    {
        Win.Main.ToggleMaximize();
    }

    public void OnWinClose()
    {
        if (Win.Lyrics.IsClose || !Win.Lyrics.IsShow)
            Win.CloseAll();
        else
            Win.Main.Hide();
    }

    public void OpenWinSettings()
    {
        Win.Settings.Open();
    }

    public void OpenWinPerfObserver()
    {
        Win.PerfMeasurer.Open();
    }

    public void OpenWinLogViewer()
    {
        Win.LogViewer.Open();
    }

    public void OpenWinAbout()
    {
    }

    private static readonly I18nService i18nService = Service.Instance.I18n;

    public string I18nSetting { get; } = i18nService.Get(
        I18n.Settings);

    public string I18nLogViewer { get; } = i18nService.Get(
        I18n.LogViewer);

    public string I18nPerfObserver { get; } = i18nService.Get(
        I18n.PerformanceObserver);

    public string I18nAbout { get; } = i18nService.Get(
        I18n.About);
}
