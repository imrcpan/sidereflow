using System;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using ExCSS;
using SidereFlow.Core;
using SidereFlow.Desktop.Presentation.Pages;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Media.Audio;

namespace SidereFlow.Desktop.Store;

public partial class StateStore : ObservableObject
{
    [ObservableProperty] private bool pagePlaylistRequireShown = true;
    [ObservableProperty] private bool winLyricsRequireShown = false;
    [ObservableProperty] private bool isPlaying = false;
    [ObservableProperty] private string playerCurrentTime = SFCore.ProgressZeroTimeStr;
    [ObservableProperty] private string playerTotalTime = SFCore.ProgressZeroTimeStr;
    [ObservableProperty] private TimeSpan playerTotalTimeValue = TimeSpan.Zero;
    [ObservableProperty] private double playerProgressPercent = 0;
    [ObservableProperty] private int winLyricsWidth = 600;
    [ObservableProperty] private int winLyricsHeight = 100;
    [ObservableProperty] private bool chosenMediaCoverExist = false;
    [ObservableProperty] private Bitmap? chosenMediaCover = null;
}
