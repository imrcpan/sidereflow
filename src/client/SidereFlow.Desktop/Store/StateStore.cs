using System;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using ExCSS;
using SidereFlow.Core;
using SidereFlow.Desktop.Localization;
using SidereFlow.Desktop.Presentation.Pages;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Desktop.Settings;
using SidereFlow.Media.Audio;

namespace SidereFlow.Desktop.Store;

public partial class StateStore(I18nService i18nService) : ObservableObject
{
    [ObservableProperty] private bool pagePlaylistRequireShown = true;
    [ObservableProperty] private bool isPlaying = false;
    [ObservableProperty] private string playerCurrentTime = SFCore.ProgressZeroTimeStr;
    [ObservableProperty] private string playerTotalTime = SFCore.ProgressZeroTimeStr;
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
    [ObservableProperty] private SettingModel setting = new(i18nService);
}
