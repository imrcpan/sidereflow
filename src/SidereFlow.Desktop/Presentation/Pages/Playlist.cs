using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SidereFlow.Desktop.Localization;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Desktop.Services;
using SidereFlow.Infra.Logging;
using SidereFlow.MediaSource.Playlist;
using SidereFlow.MediaSource.Types;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PlaylistView : UserControl
{
    private readonly PlaylistViewModel model;
    private static readonly Logger logger = Logger.GetDefault();

    private readonly MenuFlyout playlistMenu;
    private readonly int playlistMenuInitCount;

    public PlaylistView()
    {
        InitializeComponent();

        playlistMenu = (MenuFlyout)PlaylistButton.Flyout!;
        playlistMenuInitCount = playlistMenu.Items.Count;

        model = new PlaylistViewModel();
        DataContext = model;

        _ = PlaylistMenuInitAsync();

        Service.Instance.Event.OnPlaylistUpdate.SetCallback(
            key: nameof(PlaylistView),
            callback: () => UpdatePlaylistMenu(
                Service.Instance.MediaLibrary.PlaylistConfigs),
            uiThread: true);

        Service.Instance.Event.PlaylistGoBack.SetCallback(
            key: nameof(PlaylistView),
            callback: model.PlaylistGoBackAsync,
            uiThread: true);

        Service.Instance.Event.PlaylistGoNext.SetCallback(
            key: nameof(PlaylistView),
            callback: model.PlaylistGoNextAsync,
            uiThread: true);
    }

    public async void OnItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        try
        {
            await model.OnItemDoubleTappedAsync(sender, e);
        }
        catch (Exception ex)
        {
            logger.Error($"PlaylistView Error at OnItemDoubleTapped: {ex}");
        }
    }

    private void UpdatePlaylistMenu(List<PlaylistConfig> configs)
    {
        PlaylistMenuClear();
        foreach (var config in configs)
        {
            playlistMenu.Items.Add(NewPlaylistMenuItem(
                displayText: config.Name,
                OnClickSelect: () => OnPlaylistSelectClick(config),
                OnClickMore: () => OnPlaylistMoreClick(config.Id)));
        }
    }

    private async Task PlaylistMenuInitAsync()
    {
        var media = Service.Instance.MediaLibrary;
        await media.InitCompleteAsync();
        UpdatePlaylistMenu(media.PlaylistConfigs);
    }

    private void PlaylistMenuClear()
    {
        var idxRmEnd = playlistMenu.Items.Count - 1;
        var idxRmStart = playlistMenuInitCount;
        if (idxRmStart > idxRmEnd)
            return;
        for (var i = idxRmEnd; i >= idxRmStart; i--)
        {
            playlistMenu.Items.RemoveAt(idxRmStart);
        }
    }

    private static MenuItem NewPlaylistMenuItem(
        string displayText,
        Func<Task> OnClickSelect,
        Action OnClickMore)
    {
        const string themeKey = "SelectListMenuItemTheme";
        var theme = Application.Current!.Resources[themeKey];
        if (theme == null)
        {
            var ex = new NullReferenceException();
            var stackTrace = Environment.StackTrace;
            logger.Panic($"Theme {themeKey} is null.",
                $"{ex}{Environment.NewLine}Stack Trace:{Environment.NewLine}{stackTrace}");
        }
        return new MenuItem
        {
            FontSize = 14,
            Width = 280,
            Theme = (ControlTheme)theme!,
            Command = new AsyncRelayCommand(OnClickSelect),
            Header = new Border
            {
                Width = 280,
                Height = 26,
                Background = Brushes.Transparent,
                Padding = new Thickness(12, 0, 12, 0),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        new TextBlock
                        {
                            Text = displayText,
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            TextWrapping = TextWrapping.NoWrap,
                        }
                    }
                }
            }
        };
    }

    private Task OnPlaylistSelectClick(PlaylistConfig config)
    {
        return model.SwitchPlaylistChosenAsync(config);
    }

    public static void OnPlaylistMoreClick(string id)
    {
        logger.Info($"playlist more - {id}");
    }
}

public partial class PlaylistViewModel : ViewModelBase
{
    private const int defaultWidth = 300;
    public static int DefaultWidth => defaultWidth;

    private static readonly Logger logger = Logger.GetDefault();

    public static StateStore StateStore { get; } = Service.Instance.StateStore;

    public Task OnItemDoubleTappedAsync(object? sender, TappedEventArgs e)
    {
        var control = e.Source as Control;
        if (control?.DataContext is not SourceItemDisplay item)
            return Task.CompletedTask;
        logger.Info($"Playlist select item <{item.SourceItem.Filename}>.");
        HistoryNew(item);
        return Service.Instance.Event.SwitchPlayingAsync(chosenPlaylist, item);
    }

    [ObservableProperty] private string searchInput = string.Empty;

    [ObservableProperty] private SourceItemDisplayGroup searchResult =
        SourceItemDisplayGroup.Empty;

    [ObservableProperty] private bool onSearch = false;

    private PlaylistSearch? search = null;

    partial void OnSearchInputChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            OnSearch = false;
            return;
        }
        OnSearch = true;
        SearchResult = new SourceItemDisplayGroup(search?
            .Search(value)
            .ToList() ?? []);
    }

    private void ResetSearchStatus()
    {
        OnSearch = false;
        SearchResult = SourceItemDisplayGroup.Empty;
    }

    public string I18nSearchResult { get; } = Service.Instance.I18n.Get(
        I18n.Playlist_SearchResult);

    public string I18nPlaylist { get; } = Service.Instance.I18n.Get(
        I18n.Playlist);

    public string I18nPlaylistRescan { get; } = Service.Instance.I18n.Get(
        I18n.Playlist_Rescan);

    public string I18nPlaylistView { get; } = Service.Instance.I18n.Get(
        I18n.Playlist_View);

    public string I18nPlaylistSort { get; } = Service.Instance.I18n.Get(
        I18n.Playlist_Sort);

    public string I18nCreateNewPlaylist { get; } = Service.Instance.I18n.Get(
        I18n.Playlist_CreateNewPlaylist);

    public string I18nEditConfigurations { get; } = Service.Instance.I18n.Get(
        I18n.Playlist_EditConfigurations);

    [ObservableProperty] private string playlistSelectDisplay = Service.Instance.I18n.Get(
        I18n.Playlist_ClickToSelectPlaylist);

    public void ClickAddPlaylist()
    {
        Win.PlaylistAdd.Open();
    }

    public void ClickEditConfigurations()
    {
        Win.WinPlaylistConfig.Open();
    }

    public async Task OnRescanClick()
    {
        if (chosenPlaylist == null)
            return;
        await SwitchPlaylistChosenAsync(chosenPlaylist);
    }

    [ObservableProperty] private SourceItemDisplayGroup chosenPlaylistItems = new([]);

    private PlaylistConfig? chosenPlaylist = null;

    private int isSwitching = 0;

    public async Task SwitchPlaylistChosenAsync(PlaylistConfig config)
    {
        if (Interlocked.CompareExchange(ref isSwitching, 1, 0) != 0)
            return;
        try
        {
            PlaylistSelectDisplay = config.Name;
            ChosenPlaylistItems = SourceItemDisplayGroup.Empty;
            search = null;
            ResetSearchStatus();
            HistoryClear();
            SearchInput = string.Empty;
            chosenPlaylist = config;
            var media = Service.Instance.MediaLibrary;
            if (!media.PlaylistLoaders.TryGetValue(config.Id, out var loader))
            {
                logger.Error($"No loader for playlist id=<{config.Id}> name=<{config.Name}>.");
                return;
            }
            await loader.FullScanAsync(10);
            var source = loader.GetSource();
            ChosenPlaylistItems = new SourceItemDisplayGroup(source.Items);
            search = source.Search;
        }
        finally
        {
            Interlocked.Exchange(ref isSwitching, 0);
        }
    }

    private List<SourceItemDisplay> playlistPlayHistory = [];
    private readonly Lock playlistPlayHistoryLock = new();

    private int playlistPlayPosition = 0;

    private void HistoryLengthCheck()
    {
        lock (playlistPlayHistoryLock)
        {
            while (true)
            {
                if (playlistPlayHistory.Count < 100)
                    break;
                playlistPlayHistory.RemoveAt(0);
            }
        }
    }

    private void HistoryClear()
    {
        lock (playlistPlayHistoryLock)
        {
            playlistPlayHistory = [];
            playlistPlayPosition = 0;
        }
    }

    private void HistoryNew(SourceItemDisplay item)
    {
        lock (playlistPlayHistoryLock)
        {
            var count = playlistPlayHistory.Count;
            if (count == 0)
            {
                playlistPlayHistory.Add(item);
                playlistPlayPosition = 0;
                return;
            }
            HistoryLengthCheck();
            playlistPlayHistory = playlistPlayHistory.GetRange(0, playlistPlayPosition + 1);
            var latest = playlistPlayHistory[playlistPlayPosition];
            if (!ReferenceEquals(item.SourceItem, latest.SourceItem))
            {
                playlistPlayHistory.Add(item);
                playlistPlayPosition += 1;
            }
        }
    }

    public async Task PlaylistGoBackAsync()
    {
        if (StateStore.Playmode == Playmode.SingleCircle)
        {
            await Service.Instance.Event.SwitchPlayingAsync(
                StateStore.ChosenMediaPlaylistInfo,
                StateStore.ChosenMediaItem);
            return;
        }
        SourceItemDisplay target;
        lock (playlistPlayHistoryLock)
        {
            if (playlistPlayPosition == 0)
                return;
            playlistPlayPosition -= 1;
            target = playlistPlayHistory[playlistPlayPosition];
        }
        await Service.Instance.Event.SwitchPlayingAsync(chosenPlaylist, target);
    }

    public async Task PlaylistGoNextAsync()
    {
        if (StateStore.Playmode == Playmode.SingleCircle)
        {
            await Service.Instance.Event.SwitchPlayingAsync(
                StateStore.ChosenMediaPlaylistInfo,
                StateStore.ChosenMediaItem);
            return;
        }
        SourceItemDisplay target;
        lock (playlistPlayHistoryLock)
        {
            if (playlistPlayPosition < playlistPlayHistory.Count - 1)
            {
                playlistPlayPosition += 1;
                target = playlistPlayHistory[playlistPlayPosition];
            }
            else
            {
                var newItem = PlaylistNextNew();
                if (newItem == null)
                    return;
                target = newItem;
                HistoryNew(target);
            }
        }
        await Service.Instance.Event.SwitchPlayingAsync(chosenPlaylist, target);
    }

    private SourceItemDisplay? PlaylistNextNew()
    {
        if (StateStore.Playmode == Playmode.SingleCircle)
        {
            logger.Fatal("Playmode.SingleCircle should not call PlaylistNextNew.");
            return null;
        }
        var playlist = ChosenPlaylistItems.MediaItems;
        if (playlist.Length == 0)
            return null;
        var playlistPosition = -1;
        if (playlistPlayHistory.Count > 0)
        {
            var current = playlistPlayHistory[playlistPlayPosition];
            for (var i = 0; i < playlist.Length; i++)
            {
                if (playlist[i].SourceItem == current.SourceItem)
                    playlistPosition = i;
            }
        }
        if (StateStore.Playmode == Playmode.Circle)
        {
            var next = playlistPosition + 1;
            if (next > playlist.Length - 1)
                next = 0;
            return playlist[next];
        }
        else if (StateStore.Playmode == Playmode.Shuffle)
        {
            var next = (int)Random.Shared.NextInt64(0, playlist.Length);
            if (next == playlistPosition)
                next += 1;
            return playlist[next];
        }
        else
        {
            logger.Fatal($"Unsupported playmode <{StateStore.Playmode}>.");
            return null;
        }
    }
}
