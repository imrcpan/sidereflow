using System;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Core.Playlist;
using SidereFlow.Desktop.Presentation.Pages;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Store;

public partial class PlaylistStore(Logger logger) : ObservableObject
{
    [ObservableProperty] private bool isScanning = false;
    [ObservableProperty] private SourceItemDisplayGroup chosenPlaylistItems = new([]);
    [ObservableProperty] private SourceTree chosenPlaylistTree = SourceTree.Empty;
    [ObservableProperty] private SourceItemDisplay? chosenMediaItem = null;
}
