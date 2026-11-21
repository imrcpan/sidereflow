using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.MediaSource;
using SidereFlow.MediaSource.Types;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinPlaylistConfig : Window
{
    private readonly WinPlaylistConfigViewModel model;
    private readonly Grid? root;

    public WinPlaylistConfig()
    {
        InitializeComponent();
        model = new WinPlaylistConfigViewModel();
        DataContext = model;

        root = this.FindControl<Grid>("Root");
        AddHandler(
            PointerPressedEvent,
            OnPointerPressed,
            RoutingStrategies.Tunnel);

        Service.Instance.Event.OnPlaylistUpdate.SetCallback(
            key: nameof(WinPlaylistConfig),
            callback: model.UpdateConfigs,
            uiThread: true);

        _ = model.Init();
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

    private void ConfigMenuPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        if (sender is Control control &&
            control.DataContext is PlaylistConfigDisplay item)
        {
            model.PlaylistSetChosen(item);
        }
    }

    private void DeletePageQuit(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Grid grid && grid == sender)
        {
            model.DeleteConfirmCancel();
        }
    }
}

public partial class WinPlaylistConfigViewModel : ViewModelBase
{
    public void OnWinMinimize()
    {
        Win.WinPlaylistConfig.Minimize();
    }

    public void OnWinClose()
    {
        Win.WinPlaylistConfig.Close();
    }

    [ObservableProperty] private PlaylistConfigDisplay[] playlistConfigs = [];
    [ObservableProperty] private PlaylistConfigDisplay playlistConfigChosen = new(null);

    public async Task Init()
    {
        await Service.Instance.MediaLibrary.InitCompleteAsync();
        UpdateConfigs();
    }

    public void PlaylistSetChosen(PlaylistConfigDisplay chosen)
    {
        PlaylistConfigChosen.Active = false;
        PlaylistConfigChosen = chosen;
        chosen.Active = true;
        PlaylistChosenInfoUpdate();
    }

    public void UpdateConfigs()
    {
        try
        {
            PlaylistConfigs = Service.Instance.MediaLibrary
                .PlaylistConfigs
                .Select(x => new PlaylistConfigDisplay(x))
                .ToArray();
            var chosenKey = PlaylistConfigChosen.Value?.Id;
            if (chosenKey == null)
            {
                PlaylistConfigChosen = new PlaylistConfigDisplay(null);
                ErrorNote = string.Empty;
                InfoNote = string.Empty;
                ShowErrorNote = false;
                return;
            }
            PlaylistConfigChosen =
                PlaylistConfigs
                    .FirstOrDefault(x => x.Value?.Id == chosenKey)
                ?? new PlaylistConfigDisplay(null);
            PlaylistConfigChosen.Active = true;
        }
        finally
        {
            InputName = PlaylistConfigChosen.Value?.Name ?? string.Empty;
            InputDescription = PlaylistConfigChosen.Value?.Description ?? string.Empty;
            InputPath = PlaylistConfigChosen.Value?.Path ?? string.Empty;
        }
    }

    private void PlaylistChosenInfoUpdate()
    {
        InputName = PlaylistConfigChosen.Value?.Name ?? string.Empty;
        InputDescription = PlaylistConfigChosen.Value?.Description ?? string.Empty;
        InputPath = PlaylistConfigChosen.Value?.Path ?? string.Empty;
        ErrorNote = string.Empty;
        InfoNote = string.Empty;
        ShowErrorNote = false;
    }

    [ObservableProperty] private string inputName = string.Empty;
    [ObservableProperty] private string inputDescription = string.Empty;
    [ObservableProperty] private string inputPath = string.Empty;

    [ObservableProperty] private string errorNote = string.Empty;
    [ObservableProperty] private string infoNote = string.Empty;
    [ObservableProperty] private bool showErrorNote = false;

    public async Task OnSave()
    {
        if (PlaylistConfigChosen.Value == null)
            return;
        var media = Service.Instance.MediaLibrary;
        if (string.IsNullOrWhiteSpace(InputName))
        {
            ShowErrorNote = true;
            ErrorNote = "Name cannot be empty.";
            return;
        }
        if (InputName != PlaylistConfigChosen.Value.Name &&
            media.PlaylistNameExist(InputName))
        {
            ShowErrorNote = true;
            ErrorNote = "Name already exists.";
            return;
        }
        ShowErrorNote = false;
        ErrorNote = string.Empty;
        InfoNote = "Saving...";
        await media.PlaylistAddOrUpdateAsync(new PlaylistConfig()
        {
            Id = PlaylistConfigChosen.Value.Id,
            DriverType = PlaylistConfigChosen.Value.DriverType,
            Name = InputName,
            Description = InputDescription,
            Path = InputPath,
            CreateTimeUtc = DateTimeOffset.UtcNow,
            EditTimeUtc = DateTimeOffset.UtcNow,
        });
        InfoNote = "Saved!";
        Service.Instance.Event.OnPlaylistUpdate.Action();
    }

    public async Task OnDelete()
    {
        if (PlaylistConfigChosen.Value == null)
            return;
        ShowDeletePage = true;
    }

    [ObservableProperty] private bool showDeletePage = false;

    public void DeleteConfirmCancel()
    {
        ShowDeletePage = false;
    }

    public async Task DeleteConfirmSure()
    {
        if (PlaylistConfigChosen.Value == null)
            return;
        var media = Service.Instance.MediaLibrary;
        await media.PlaylistDeleteAsync(PlaylistConfigChosen.Value.Id);
        Service.Instance.Event.OnPlaylistUpdate.Action();
        ShowDeletePage = false;
    }
}
