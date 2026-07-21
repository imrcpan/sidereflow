using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinMain : WinBase
{
    private Grid? root;

    public WinMain()
    {
        InitializeComponent();
        DataContext = new WinMainViewModel();

        root = this.FindControl<Grid>("Root");
        AddHandler(
            PointerPressedEvent,
            OnPointerPressed,
            RoutingStrategies.Tunnel);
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
