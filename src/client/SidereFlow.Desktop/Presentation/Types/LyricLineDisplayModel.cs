using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Media.Audio;

namespace SidereFlow.Desktop.Presentation.Types;

public partial class LyricLineDisplayModel(LyricLine line) : ObservableObject
{
    public LyricLine Line { get; } = line;
    public string Text { get; } = line?.Text ?? string.Empty;
    [ObservableProperty] private int fontSize = 12;
    [ObservableProperty] private IBrush fontColor = new ImmutableSolidColorBrush(Colors.White);
    [ObservableProperty] private bool focus = false;
    [ObservableProperty] private Thickness margin = new Thickness(0);
}
