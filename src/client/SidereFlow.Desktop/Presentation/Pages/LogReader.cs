using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;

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
    [ObservableProperty] private string logContent = string.Empty;

    public void UpdateTaskAdd()
    {
        Service.Instance.Event.Interval300msCallbacks["LogReaderView.Update"] = Update;
    }

    public void UpdateTaskRemove()
    {
        Service.Instance.Event.Interval300msCallbacks["LogReaderView.Update"] = null;
    }

    
    public void Update()
    {
        LogContent = Service.Instance.Logger.ReadLog();
    }
}
