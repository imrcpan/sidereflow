using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Playback.Audio;

namespace SidereFlow.Desktop.Presentation.Types;

public partial class LyricLineDisplay(LyricLine line) : ObservableObject
{
    public LyricLine Value { get; } = line;
    public string Text { get; } = line?.Text ?? string.Empty;
    public bool IsEmpty { get; } = string.IsNullOrWhiteSpace(line?.Text);
    [ObservableProperty] private int fontSize = 12;
    [ObservableProperty] private IBrush fontColor = new ImmutableSolidColorBrush(Colors.White);
    [ObservableProperty] private bool focus = false;
    [ObservableProperty] private Thickness margin = new Thickness(0);
}
