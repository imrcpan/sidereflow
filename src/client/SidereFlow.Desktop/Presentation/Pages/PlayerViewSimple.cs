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
    private readonly PlayerViewSimpleViewModel model;

    public PlayerViewSimpleView()
    {
        InitializeComponent();
        model = new PlayerViewSimpleViewModel();
        DataContext = model;
        Service.Instance.Event.WinMainResizeCallbacks
            [nameof(PlayerViewSimpleView)] = model.UpdateSize;
        model.UpdateSize();
    }

    protected override void OnAttachedToVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Service.Instance.Event.ChosenMediaCoverUpdateCallbacks
            [nameof(PlayerViewSimpleView)] = model.UpdateSize;
    }

    protected override void OnDetachedFromVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Service.Instance.Event.ChosenMediaCoverUpdateCallbacks
            [nameof(PlayerViewSimpleView)] = null;
    }
}

public partial class PlayerViewSimpleViewModel : ViewModelBase
{
    public static StateStore StateStore { get; } = Service.Instance.StateStore;

    [ObservableProperty] private int imgSize = 32;
    private static int BottomHeight => PlayerControlBarViewModel.TotalHeight;
    public Thickness PaddingForBottom { get; } = new(0, 0, 0, BottomHeight);

    public void UpdateSize()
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
        var imgMaxWidth = (int)(width / 4);
        var imgMaxHeight = (int)(height * 2 / 3);
        var newSize = Math.Min(imgMaxWidth, imgMaxHeight);
        if (ImgSize != newSize)
            ImgSize = newSize;
    }
}
