using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Infra.Logging;
using SidereFlow.Playback.Audio;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class ScrollLyricsView : UserControl
{
    private static readonly Logger logger = Logger.GetDefault();
    private readonly ScrollLyricsViewModel model;

    public ScrollLyricsView()
    {
        InitializeComponent();
        model = new ScrollLyricsViewModel();
        model.ScrollToItemTop = ScrollToItemTop;
        DataContext = model;
        Service.Instance.Event.OnPlayProgressUpdate.SetCallback(
            key: nameof(ScrollLyricsView),
            callback: model.UpdateAsync,
            uiThread: true);
    }

    private readonly Lock animationCtsLock = new();
    private CancellationTokenSource? animationCtsLast = null;

    private async Task ScrollToItemTop(LyricLineDisplay target)
    {
        var control = LyricsItemsControl
            .GetVisualDescendants()
            .OfType<TextBlock>()
            .FirstOrDefault(x => x.DataContext == target);

        var position = control?.TranslatePoint(
            new Point(0, 0),
            LyricsScrollViewer);

        if (position is null)
            return;

        var targetY = LyricsScrollViewer.Offset.Y + position.Value.Y;

        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(300),
            Easing = new CubicEaseOut(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(1),
                    Setters =
                    {
                        new Setter(
                            ScrollViewer.OffsetProperty,
                            new Vector(0, targetY))
                    }
                }
            }
        };

        var cts = new CancellationTokenSource();
        lock (animationCtsLock)
        {
            animationCtsLast?.Cancel();
            animationCtsLast = cts;
        }

        try
        {
            await animation.RunAsync(LyricsScrollViewer, cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            lock (animationCtsLock)
            {
                if (ReferenceEquals(animationCtsLast, cts))
                    animationCtsLast = null;
            }
            cts.Dispose();
        }
    }

    public void LyricLinePointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is TextBlock textBlock)
        {
            if (ReferenceEquals(textBlock.Foreground, model.LineFontColorNormal))
                textBlock.Foreground = model.LineFontColorHover;
        }
    }

    public void LyricLinePointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is TextBlock textBlock)
        {
            if (ReferenceEquals(textBlock.Foreground, model.LineFontColorHover))
                textBlock.Foreground = model.LineFontColorNormal;
        }
    }

    public async void LyricLinePointerPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        try
        {
            if (sender is not TextBlock textBlock)
                return;

            if (textBlock.DataContext is not LyricLineDisplay lyricLine)
                return;

            var time = lyricLine.Value.StartTime;
            logger.Info($"Click lyric line and seek to {time.TotalSeconds:F1} s.");
            await Service.Instance.Event.SeekByTimeAsync(time);
            await Service.Instance.Event.PlayerDoPlayAsync();
        }
        catch (Exception ex)
        {
            logger.Error($"{nameof(ScrollLyricsView)} Error at LyricLinePointerPressed: {ex}");
        }
    }
}

public partial class ScrollLyricsViewModel : ViewModelBase
{
    private LyricLine[] LyricLinesRaw { get; set; } = [];
    [ObservableProperty] private LyricLineDisplay[] linesDisplay = [];
    [ObservableProperty] private bool hasLyrics = false;
    [ObservableProperty] private int currentIndex = -1;
    private LyricLineDisplay? lineLastFocus = null;

    public int FontSize { get; set; } = 20;
    public int LineSpace { get; set; } = 10;

    public async Task UpdateAsync()
    {
        var lyrics = await Service.Instance.PlayerCore.GetLyricProgressAsync(null);
        var lines = lyrics?.Lines ?? [];
        var lineDiff = false;

        if (!ReferenceEquals(LyricLinesRaw, lines))
        {
            LinesDisplayReset(lines);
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

    public readonly IBrush LineFontColorFocus =
        new ImmutableSolidColorBrush(Colors.White);

    public readonly IBrush LineFontColorNormal =
        new ImmutableSolidColorBrush(Color.FromArgb(
            (byte)(255 * 0.60), 255, 255, 255));

    public readonly IBrush LineFontColorHover =
        new ImmutableSolidColorBrush(Color.FromArgb(
            (byte)(255 * 0.85), 255, 255, 255));

    private void LinesDisplayReset(LyricLine[] newLines)
    {
        LyricLinesRaw = newLines;
        LinesDisplay = newLines
            .Select(x => new LyricLineDisplay(x))
            .ToArray();
        HasLyrics = LinesDisplay.Length > 0;
        foreach (var line in LinesDisplay)
        {
            line.Margin = new Thickness(0, 0, 0, LineSpace);
            line.FontSize = FontSize;
            line.Focus = false;
            line.FontColor = LineFontColorNormal;
        }
    }

    [ObservableProperty] private Vector scrollOffset = new(0, 0);
    public Func<LyricLineDisplay, Task>? ScrollToItemTop = null;

    private void OnLineDiff()
    {
        lineLastFocus?.Focus = false;
        lineLastFocus?.FontColor = LineFontColorNormal;

        var indexFocus = CurrentIndex;
        if (indexFocus < 0)
            return;

        var lineFocus = LinesDisplay[indexFocus];
        lineFocus.Focus = true;
        lineFocus.FontColor = LineFontColorFocus;
        lineLastFocus = lineFocus;

        var indexScroll = indexFocus;
        while (true)
        {
            indexScroll -= 1;
            if (indexScroll <= 0)
            {
                indexScroll = 0;
                break;
            }
            if (!LinesDisplay[indexScroll].IsEmpty)
                break;
        }
        ScrollToItemTop?.Invoke(LinesDisplay[indexScroll]);
    }
}
