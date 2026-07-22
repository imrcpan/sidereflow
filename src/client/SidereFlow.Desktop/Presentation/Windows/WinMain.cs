using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinMain : Window
{
    private readonly Grid? root;

    public WinMain()
    {
        InitializeComponent();
        DataContext = new WinMainViewModel();

        root = this.FindControl<Grid>("Root");
        AddHandler(
            PointerPressedEvent,
            OnPointerPressed,
            RoutingStrategies.Tunnel);
        SizeChanged += OnSizeChanged;
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var newSize = e.NewSize;
        var callbacks = Service.Instance.Event.WinMainResizeCallbacks;
        foreach (var (key, callback) in callbacks)
        {
            try
            {
                callback?.Invoke(newSize.Width, newSize.Height);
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

public class WinMainViewModel : ViewModelBase
{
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
        Win.Main.Close();
    }
}
