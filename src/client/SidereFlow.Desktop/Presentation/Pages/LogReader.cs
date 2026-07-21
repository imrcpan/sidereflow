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
    private Task? refreshTask;
    private CancellationTokenSource? cts;

    public LogReaderView()
    {
        InitializeComponent();
        model = new LogReaderViewModel();
        DataContext = model;

        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (refreshTask != null)
            RefreshLoopTaskRelease();
        cts = new CancellationTokenSource();
        refreshTask = RefreshLoop(cts.Token);
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        RefreshLoopTaskRelease();
    }

    private void RefreshLoopTaskRelease()
    {
        if (refreshTask == null)
            return;
        cts?.Cancel();
        refreshTask = null;
        cts = null;
    }

    private async Task RefreshLoop(CancellationToken token)
    {
        while (true)
        {
            if (token.IsCancellationRequested)
                break;
            model.Refresh();
            await Task.Delay(500, token);
        }
    }
}

public partial class LogReaderViewModel : ViewModelBase
{
    [ObservableProperty] private string logContent = string.Empty;
    public int BottomHeight { get; } = PlayerControlBarViewModel.TotalHeight + 18;

    public void Refresh()
    {
        LogContent = Service.Instance.Logger.ReadLog();
    }
}
