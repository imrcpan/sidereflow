using Avalonia.Controls;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinPlaylist : Window
{
    public WinPlaylist()
    {
        InitializeComponent();
        DataContext = new WinPlaylistViewModel();
    }
}

public class WinPlaylistViewModel : ViewModelBase
{
}
