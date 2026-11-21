using System;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Pages;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.MediaSource.Types;
using SidereFlow.Player;

namespace SidereFlow.Desktop.Services;

public partial class StateStore : ObservableObject
{
    [ObservableProperty] private PlaylistConfig? chosenMediaPlaylistInfo = null;
    [ObservableProperty] private SourceItemDisplay? chosenMediaItem = null;
    [ObservableProperty] private bool hasMediaItemChosen = false;

    [ObservableProperty] private bool pagePlaylistRequireShown = true;
    [ObservableProperty] private bool isPlaying = false;

    [ObservableProperty] private string playerCurrentTime = PlayerCore.ProgressZeroTimeStr;
    [ObservableProperty] private string playerTotalTime = PlayerCore.ProgressZeroTimeStr;
    [ObservableProperty] private TimeSpan playerCurrentTimeValue = TimeSpan.Zero;
    [ObservableProperty] private TimeSpan playerTotalTimeValue = TimeSpan.Zero;
    [ObservableProperty] private double playerProgressPercent = 0;

    [ObservableProperty] private int winLyricsWidth = 600;
    [ObservableProperty] private int winLyricsHeight = 100;

    [ObservableProperty] private bool chosenMediaCoverExist = false;
    [ObservableProperty] private Bitmap? chosenMediaCover = null;
    [ObservableProperty] private Bitmap? randomCover = null;
    [ObservableProperty] private int randomCoverLastId = -1;

    [ObservableProperty] private bool winSpectrumViewerOpened = false;

    [ObservableProperty] private bool chosenMediaShowTitle = false;
    [ObservableProperty] private string chosenMediaTitleText = string.Empty;
    [ObservableProperty] private string chosenMediaAuthorText = string.Empty;

    [ObservableProperty] private Playmode playmode = Playmode.Circle;
}
