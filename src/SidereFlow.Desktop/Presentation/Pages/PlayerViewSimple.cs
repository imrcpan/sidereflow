using System;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Desktop.Services;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PlayerViewSimpleView : DisposableUserControl
{
    private readonly PlayerViewSimpleViewModel model;

    public PlayerViewSimpleView()
    {
        InitializeComponent();
        model = new PlayerViewSimpleViewModel();
        DataContext = model;
        Service.Instance.Event.OnWinMainResize.SetCallback(
            key: nameof(PlayerViewSimpleView),
            callback: model.OnWinResize,
            uiThread: true);
        model.OnWinResize();
    }

    protected override void OnAttachedToVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Service.Instance.Event.ChosenMediaCoverUpdate.SetCallback(
            key: nameof(PlayerViewSimpleView),
            callback: model.OnWinResize,
            uiThread: true);
    }

    protected override void OnDetachedFromVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Service.Instance.Event.ChosenMediaCoverUpdate.SetCallback(
            key: nameof(PlayerViewSimpleView),
            callback: null,
            uiThread: true);
    }

    public override void Dispose()
    {
        Service.Instance.Event.OnWinMainResize.SetCallback(
            key: nameof(PlayerViewSimpleView),
            callback: null,
            uiThread: true);
    }
}

public partial class PlayerViewSimpleViewModel : ViewModelBase
{
    public static StateStore StateStore { get; } = Service.Instance.StateStore;

    [ObservableProperty] private int imgSize;
    [ObservableProperty] private int lyricWidth;
    [ObservableProperty] private int lyricHeight;
    [ObservableProperty] private int interSpace = 80;

    public void OnWinResize()
    {
        var size = Win.Main.GetSize();
        if (size == null)
            return;
        UpdateSize(size.Value.Width, size.Value.Height);
    }

    private void UpdateSize(double width, double height)
    {
        if (StateStore.PagePlaylistRequireShown)
            width -= PlaylistViewModel.DefaultWidth;
        var imgMaxWidth = (int)(width / 2);
        var imgTargetSize = (int)(height * 0.3);
        var newSize = Math.Min(imgMaxWidth, imgTargetSize);
        ImgSize = newSize;
        var targetInterSpace = ImgSize / 2;
        var maxInterSpace = (width / 2 - newSize) / 2;
        InterSpace = Math.Min(targetInterSpace, (int)maxInterSpace);
        LyricWidth = (int)(width / 2 - InterSpace);
        LyricHeight = (int)(ImgSize * 1.35);
    }
}
