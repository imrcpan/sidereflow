using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.MediaSource;
using SidereFlow.MediaSource.Types;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinPlaylistAdd : Window
{
    private readonly Grid? root;

    public WinPlaylistAdd()
    {
        InitializeComponent();
        DataContext = new WinPlaylistAddViewModel();

        root = this.FindControl<Grid>("Root");
        AddHandler(
            PointerPressedEvent,
            OnPointerPressed,
            RoutingStrategies.Tunnel);
    }

    protected void OnTitleBarPointerPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2)
        {
            e.Handled = true;
            return;
        }

        BeginMoveDrag(e);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var source = e.Source as Control;
        if (source?.GetSelfAndVisualAncestors().OfType<TextBox>().Any() == true)
            return;
        root?.Focus();
    }
}

public partial class WinPlaylistAddViewModel : ViewModelBase
{
    public void OnWinMinimize()
    {
        Win.PlaylistAdd.Minimize();
    }

    public void OnWinClose()
    {
        Win.PlaylistAdd.Close();
    }

    [ObservableProperty] private string inputName = string.Empty;
    [ObservableProperty] private string inputDescription = string.Empty;
    [ObservableProperty] private string inputPath = string.Empty;

    [ObservableProperty] private string errorNote = string.Empty;
    [ObservableProperty] private string infoNote = string.Empty;
    [ObservableProperty] private bool showErrorNote = false;

    public async Task OnCreate()
    {
        var media = Service.Instance.MediaLibrary;
        if (string.IsNullOrWhiteSpace(InputName))
        {
            ShowErrorNote = true;
            ErrorNote = "Name cannot be empty.";
            return;
        }
        if (media.PlaylistNameExist(InputName))
        {
            ShowErrorNote = true;
            ErrorNote = "Name already exists.";
            return;
        }
        ShowErrorNote = false;
        ErrorNote = string.Empty;
        InfoNote = "Creating...";
        await media.PlaylistAddOrUpdateAsync(new PlaylistConfig()
        {
            Id = MediaLibrary.NewPlaylistId(),
            DriverType = PlaylistDriverType.LocalFs,
            Name = InputName,
            Description = InputDescription,
            Path = InputPath,
            CreateTimeUtc = DateTimeOffset.UtcNow,
            EditTimeUtc = DateTimeOffset.UtcNow,
        });
        Win.PlaylistAdd.Close();
        Service.Instance.Event.OnPlaylistUpdate.Action();
    }
}
