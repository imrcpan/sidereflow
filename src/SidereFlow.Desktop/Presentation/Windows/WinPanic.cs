using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinPanic : Window
{
    public WinPanic()
    {
        InitializeComponent();
        DataContext = new WinPanicViewModel();
    }

    protected void OnTitleBarPointerPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2)
        {
            Win.Panic.ToggleMaximize();
            e.Handled = true;
            return;
        }

        BeginMoveDrag(e);
    }

    private async void OnCopyMessage(object? sender, RoutedEventArgs e)
    {
        var text = Logger.GetDefault().PanicMessage.PrintStr;
        var topLevel = GetTopLevel(this);
        topLevel?.Clipboard?.SetTextAsync(text).Wait();
    }
}

public class WinPanicViewModel : ViewModelBase
{
    public string PanicPrintStr { get; } = Logger.GetDefault().PanicMessage.PrintStr;

    public void OnWinMinimize()
    {
        Win.Panic.Minimize();
    }

    public void OnWinMaximize()
    {
        Win.Panic.ToggleMaximize();
    }

    public void OnWinClose()
    {
        Win.CloseAll(closePanic: true);
    }
}
