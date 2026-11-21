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

public partial class WinSpectrum : Window
{
    private readonly Grid? root;

    public WinSpectrum()
    {
        InitializeComponent();
        DataContext = new WinSpectrumViewModel();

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
            Win.Spectrum.ToggleMaximize();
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

public class WinSpectrumViewModel : ViewModelBase
{
    public void OnWinMinimize()
    {
        Win.Spectrum.Minimize();
    }

    public void OnWinMaximize()
    {
        Win.Spectrum.ToggleMaximize();
    }

    public void OnWinClose()
    {
        Service.Instance.Event.WinSpectrumViewerClose();
    }
    
    public string I18nSpectrumViewer { get; } = Service.Instance.I18n.Get(
        I18n.SpectrumViewer);
}
