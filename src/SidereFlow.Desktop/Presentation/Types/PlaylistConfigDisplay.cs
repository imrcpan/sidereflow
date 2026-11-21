using System;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.MediaSource.Types;

namespace SidereFlow.Desktop.Presentation.Types;

public partial class PlaylistConfigDisplay(PlaylistConfig? config) : ObservableObject
{
    public PlaylistConfig? Value => config;

    public bool HasValue => config != null;

    [ObservableProperty] private bool active = false;
}
