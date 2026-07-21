using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Core.Playlist;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Desktop.Store;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PlaylistView : UserControl
{
    private readonly PlaylistViewModel model;

    public PlaylistView()
    {
        InitializeComponent();
        model = new PlaylistViewModel();
        DataContext = model;
    }

    public void OnItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        model.OnItemDoubleTapped(sender, e);
    }
}

public class PlaylistViewModel : ViewModelBase
{
    private const int defaultWidth = 300;
    public static int DefaultWidth => defaultWidth;

    private readonly Logger logger = Service.Instance.Logger;

    public static PlaylistStore PlaylistStore { get; } = Service.Instance.PlaylistStore;

    public void OnItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        var control = e.Source as Control;
        if (control?.DataContext is not SourceItemDisplay item)
            return;
        logger.Info($"Playlist select item <{item.SourceItem.Filename}>.");
        if (item == Service.Instance.PlaylistStore.ChosenMediaItem)
        {
            logger.Info("Playlist select item same as current item. Ignoring.");
            return;
        }
        item.Active = true;
        Service.Instance.PlaylistStore.ChosenMediaItem?.Active = false;
        Service.Instance.Event.SwitchPlaying(item);
    }
}
