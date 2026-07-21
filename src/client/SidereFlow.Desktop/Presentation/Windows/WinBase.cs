using Avalonia.Controls;
using Avalonia.Input;

namespace SidereFlow.Desktop.Presentation.Windows;

public class WinBase : Window
{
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
}
