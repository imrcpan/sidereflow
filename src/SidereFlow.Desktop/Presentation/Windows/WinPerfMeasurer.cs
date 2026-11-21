using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SidereFlow.Desktop.Localization;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinPerfMeasurer : Window
{
    private readonly Grid? root;

    public WinPerfMeasurer()
    {
        InitializeComponent();
        DataContext = new WinPerfMeasurerViewModel();

        root = this.FindControl<Grid>("Root");
        AddHandler(
            PointerPressedEvent,
            OnPointerPressed,
            RoutingStrategies.Tunnel);
    }

    protected void OnTitleBarPointerPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2)
        {
            Win.PerfMeasurer.ToggleMaximize();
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

public class WinPerfMeasurerViewModel : ViewModelBase
{
    public void OnWinMinimize()
    {
        Win.PerfMeasurer.Minimize();
    }

    public void OnWinMaximize()
    {
        Win.PerfMeasurer.ToggleMaximize();
    }

    public void OnWinClose()
    {
        Win.PerfMeasurer.Close();
    }

    public string I18nPerformanceObserver { get; } = Service.Instance.I18n.Get(
        I18n.PerformanceObserver);
}
