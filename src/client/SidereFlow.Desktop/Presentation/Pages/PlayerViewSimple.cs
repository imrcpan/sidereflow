using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Desktop.Store;
using SidereFlow.Media.Audio;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PlayerViewSimpleView : UserControl
{
    public PlayerViewSimpleView()
    {
        InitializeComponent();
        var model = new PlayerViewSimpleViewModel();
        DataContext = model;
        Service.Instance.Event.WinMainResizeCallbacks
            [nameof(PlayerViewSimpleView)] = model.OnWinResize;
    }
}

public partial class PlayerViewSimpleViewModel : ViewModelBase
{
    public static StateStore StateStore { get; } = Service.Instance.StateStore;

    [ObservableProperty] private double imgSize = 128;
    private static int BottomHeight => PlayerControlBarViewModel.TotalHeight;
    public Thickness PaddingForBottom { get; } = new(0, 0, 0, BottomHeight);

    public void Init()
    {
        var size = Win.Main.GetSize();
        if (size == null)
            return;
        OnWinResize(size.Value.Width, size.Value.Height);
    }

    public void OnWinResize(double width, double height)
    {
        if (StateStore.PagePlaylistRequireShown)
            width -= PlaylistViewModel.DefaultWidth;
        var imgMaxWidth = width / 4;
        var imgMaxHeight = height * 2 / 3;
        ImgSize = Math.Min(imgMaxWidth, imgMaxHeight);
    }
}
