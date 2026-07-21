using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Desktop.Store;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PlayerView : UserControl
{
    public PlayerView()
    {
        InitializeComponent();
        DataContext = new PlayerViewModel();
    }
}

public partial class PlayerViewModel : ViewModelBase
{
    public static StateStore StateStore { get; } = Service.Instance.StateStore;
    public static int PlaylistDefaultWith { get; } = PlaylistViewModel.DefaultWidth;
}
