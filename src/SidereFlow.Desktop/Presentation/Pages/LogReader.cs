using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class LogReaderView : UserControl
{
    private readonly LogReaderViewModel model;

    public LogReaderView()
    {
        InitializeComponent();
        model = new LogReaderViewModel();
        DataContext = model;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsVisibleProperty)
        {
            var visible = change.NewValue is true;
            if (visible)
                model.UpdateTaskAdd();
            else
                model.UpdateTaskRemove();
        }
    }

    protected override void OnAttachedToVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsVisible)
            model.UpdateTaskAdd();
        else
            model.UpdateTaskRemove();
    }

    protected override void OnDetachedFromVisualTree(
        VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        model.UpdateTaskRemove();
    }
}

public partial class LogReaderViewModel : ViewModelBase
{
    private static readonly Logger logger = Logger.GetDefault();

    [ObservableProperty] private string logContent = string.Empty;

    public void UpdateTaskAdd()
    {
        Service.Instance.Event.OnInterval300ms.SetCallback(
            key: nameof(LogReaderViewModel),
            callback: Update,
            uiThread: true);
    }

    public void UpdateTaskRemove()
    {
        Service.Instance.Event.OnInterval300ms.SetCallback(
            key: nameof(LogReaderViewModel),
            callback: null,
            uiThread: true);
    }

    private void Update()
    {
        LogContent = logger.ReadLog();
    }
}
