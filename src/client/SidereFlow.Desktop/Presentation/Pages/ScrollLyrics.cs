using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Media.Audio;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class ScrollLyricsView : UserControl
{
    public ScrollLyricsView()
    {
        InitializeComponent();
        var model = new ScrollLyricsViewModel();
        DataContext = model;
        Service.Instance.Event.PlayProgressUpdateCallbacks
            [nameof(ScrollLyricsView)] = model.Update;
    }
}

public partial class ScrollLyricsViewModel : ViewModelBase
{
    private LyricLine[] LyricLinesRaw { get; set; } = [];
    private LyricLineDisplayModel[] LyricLines { get; set; } = [];
    [ObservableProperty] private LyricLineDisplayModel[] lyricLinesDisplay = [];
    [ObservableProperty] private bool hasLyrics = false;
    [ObservableProperty] private int currentIndex = -1;

    public int FontSize { get; set; } = 20;
    public int LineSpace { get; set; } = 8;
    public int DisplayMaxLine { get; set; } = 7;
    public double UnfocusedOpacity { get; set; } = 0.65;

    public void Update()
    {
        var lyrics = Service.Instance.Core.GetLyricProgress(null);
        var lines = lyrics?.Lines ?? [];
        var lineDiff = false;
        if (!ReferenceEquals(LyricLinesRaw, lines))
        {
            LyricLinesRaw = lines;
            LyricLines = lines
                .Select(x => new LyricLineDisplayModel(x))
                .ToArray();
            HasLyrics = LyricLines.Length > 0;
            lineDiff = true;
        }
        var newIndex = lyrics?.CurrentIndex ?? -1;
        if (CurrentIndex != newIndex)
        {
            CurrentIndex = newIndex;
            lineDiff = true;
        }
        if (lineDiff)
            OnLineDiff();
    }

    private void OnLineDiff()
    {
        var indexFocus = CurrentIndex;
        var indexStart = CurrentIndex - 1;
        if (indexStart < 0)
            indexStart = 0;
        var indexMax = LyricLines.Length - 1;
        if (indexStart > indexMax)
        {
            RenderEmptyView();
            return;
        }
        var indexEnd = indexStart + DisplayMaxLine - 1;
        if (indexEnd > indexMax)
            indexEnd = indexMax;
        var actuallyDisplayLine = indexEnd - indexStart + 1;
        var stdDisplay = new LyricLineDisplayModel[actuallyDisplayLine];
        for (var indexCurrent = indexStart; indexCurrent <= indexEnd; indexCurrent++)
        {
            var indexDisplay = indexCurrent - indexStart;
            var line = LyricLines[indexCurrent];
            var lineTopSpace = indexDisplay == 0
                ? 0
                : LineSpace;
            line.Margin = new Thickness(0, lineTopSpace, 0, 0);
            line.FontSize = FontSize;
            line.Focus = indexCurrent == indexFocus;
            line.FontColor = line.Focus
                ? new ImmutableSolidColorBrush(Colors.White)
                : new ImmutableSolidColorBrush(Color.FromArgb(
                    (byte)(255 * 0.60), 255, 255, 255));
            stdDisplay[indexDisplay] = line;
        }
        LyricLinesDisplay = stdDisplay;
    }

    private void RenderEmptyView()
    {
        LyricLinesDisplay = [];
    }
}
