using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Infra.Performance;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PerfMeasurerView : UserControl
{
    private readonly PerfMeasurerViewModel model;

    public PerfMeasurerView()
    {
        InitializeComponent();
        model = new PerfMeasurerViewModel();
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

public partial class PerfMeasurerViewModel : ViewModelBase
{
    [ObservableProperty] private List<string> perfGroup = [];

    public void UpdateTaskAdd()
    {
        Service.Instance.Event.OnInterval300ms.SetCallback(
            key: nameof(PerfMeasurerViewModel),
            callback: Update,
            uiThread: true);
    }

    public void UpdateTaskRemove()
    {
        Service.Instance.Event.OnInterval300ms.SetCallback(
            key: nameof(PerfMeasurerViewModel),
            callback: null,
            uiThread: true);
    }

    private void Update()
    {
        var items = PerfMeasurer.GenTextReport();
        for (var i = 0; i < items.Count; i++)
        {
            items[i] = items[i].Trim();
        }
        PerfGroup = items;
    }
}
