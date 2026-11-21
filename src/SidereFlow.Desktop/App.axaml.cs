using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Infra.Performance;

namespace SidereFlow.Desktop;

public partial class App : Application
{
    public static readonly PerfItem PerfAppInitialize = PerfMeasurer.Get(
        "SidereFlow.Desktop.Init");

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Win.Main.Open();
            Win.Lyrics.Prepare();
        }
        base.OnFrameworkInitializationCompleted();
        PerfAppInitialize.End();
    }
}
