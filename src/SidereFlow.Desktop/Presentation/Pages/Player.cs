using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Desktop.Services;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PlayerView : UserControl
{
    public PlayerView()
    {
        InitializeComponent();
        var model = new PlayerViewModel();
        DataContext = model;

        Service.Instance.BackgroundStore.OnImmersiveTransparentUpdate.SetCallback(
            key: nameof(PlayerView),
            callback: model.OnPlayerTransparentChanged,
            uiThread: true);
        Service.Instance.Event.OnPlayingSwitched.SetCallback(
            key: nameof(PlayerView),
            callback: () =>
            {
                var item = Service.Instance.StateStore.ChosenMediaItem;
                UpdatePlayerView(video: item?.IsVideo ?? false);
            },
            uiThread: true);
    }

    private DisposableUserControl? view = null;

    private void UpdatePlayerView(bool video)
    {
        ContentView.Children.Clear();
        try
        {
            view?.Dispose();
        }
        finally
        {
            view = video
                ? new PlayerViewVideo()
                : new PlayerViewSimpleView();
            ContentView.Children.Add(view);
        }
    }
}

public partial class PlayerViewModel : ViewModelBase
{
    public static StateStore StateStore { get; } = Service.Instance.StateStore;
    public static BackgroundStore Background { get; } = Service.Instance.BackgroundStore;
    public static int PlaylistDefaultWith { get; } = PlaylistViewModel.DefaultWidth;

    [ObservableProperty] private IBrush viewAreaBackground = viewAreaBgNormal;

    private static readonly ImmutableSolidColorBrush viewAreaBgNormal =
        new(Color.Parse("#0b0b0d"));

    public void OnPlayerTransparentChanged()
    {
        if (Background.ImmersiveTransparent)
            ViewAreaBackground = Brushes.Transparent;
        else
            ViewAreaBackground = viewAreaBgNormal;
    }
}
