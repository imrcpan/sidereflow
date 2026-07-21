using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class LyricsNormalView : UserControl
{
    public LyricsNormalView()
    {
        InitializeComponent();
        var model = new LyricsNormalViewModel();
        DataContext = model;
        Service.Instance.Event.UpdateLyricsCallback = model.Update;
    }
}

public partial class LyricsNormalViewModel : ViewModelBase
{
    [ObservableProperty] private string text = string.Empty;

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
}
