namespace SidereFlow.Desktop.ViewModels;

public partial class MusicPlayerViewModel : ViewModelBase
{
    public string Title { get; } = "Demo Music Player";
    public string Artist { get; } = "Sample Artist";
    public string Album { get; } = "Reference Demo";
    public string CurrentTime { get; } = "01:12";
    public string TotalTime { get; } = "03:45";
    public double Progress { get; } = 32;
    public double Volume { get; } = 72;
}
