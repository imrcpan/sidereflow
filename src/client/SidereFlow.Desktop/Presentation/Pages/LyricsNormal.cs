using System;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Store;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class LyricsNormalView : UserControl
{
    public LyricsNormalView()
    {
        InitializeComponent();
        var model = new LyricsNormalViewModel();
        DataContext = model;
        Service.Instance.Event.LyricsFontSizeChangeCallback = model.OnWinResize;
        Service.Instance.Event.PlayProgressUpdateCallbacks
            [nameof(LyricsNormalView)] = model.Update;
    }
}

public partial class LyricsNormalViewModel : ViewModelBase
{
    [ObservableProperty] private string text = string.Empty;
    [ObservableProperty] private int fontSize = ComputeFontSize();

    public void Update()
    {
        var lyric = Service.Instance.Core.GetLyricProgress(null);
        if (lyric == null || lyric.Value.CurrentIndex < 0)
        {
            Text = string.Empty;
            return;
        }
        Text = lyric.Value.Lines[lyric.Value.CurrentIndex].Text ?? string.Empty;
    }

    public void OnWinResize()
    {
        FontSize = ComputeFontSize();
    }

    private static int ComputeFontSize()
    {
        var height = Service.Instance.StateStore.WinLyricsHeight;
        return Math.Min((int)(height * 6.0 / 13.0), height - 5);
    }

    public static StateStore StateStore { get; } = Service.Instance.StateStore;
}
