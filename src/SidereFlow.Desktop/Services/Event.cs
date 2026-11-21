using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SidereFlow.Desktop.Presentation.Pages;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Infra.Logging;
using SidereFlow.MediaSource.Types;
using SidereFlow.Player;

namespace SidereFlow.Desktop.Services;

public class EventAction(string name, Action? beforeCallbacks)
{
    private readonly EventAction<byte> _event = new(
        name, _ => beforeCallbacks?.Invoke());

    public void SetCallback(string key, Action? callback, bool uiThread)
        => _event.SetCallback(key, callback, uiThread);

    public void SetCallback(string key, Func<Task>? callback, bool uiThread)
        => _event.SetCallback(key, callback, uiThread);

    public void Action()
        => _event.Action(0);
}

public class EventAction<TInput>(string name, Action<TInput>? beforeCallbacks)
{
    private static readonly Logger logger = Logger.GetDefault();

    private readonly ConcurrentDictionary<string, Action?> callbackAny = [];
    private readonly ConcurrentDictionary<string, Action?> callbackUI = [];
    private readonly ConcurrentDictionary<string, Func<Task>?> callbackAsyncAny = [];
    private readonly ConcurrentDictionary<string, Func<Task>?> callbackAsyncUI = [];

    public void SetCallback(string key, Action? callback, bool uiThread)
    {
        if (uiThread)
            SetCallbackTo(callbackUI, key, callback);
        else
            SetCallbackTo(callbackAny, key, callback);
    }

    public void SetCallback(string key, Func<Task>? callback, bool uiThread)
    {
        if (uiThread)
            SetCallbackTo(callbackAsyncUI, key, callback);
        else
            SetCallbackTo(callbackAsyncAny, key, callback);
    }

    private static void SetCallbackTo(
        ConcurrentDictionary<string, Action?> dest,
        string key, Action? callback)
    {
        if (callback != null)
            dest[key] = callback;
        if (callback == null && dest.ContainsKey(key))
            dest.TryRemove(key, out _);
    }

    private static void SetCallbackTo(
        ConcurrentDictionary<string, Func<Task>?> dest,
        string key, Func<Task>? callback)
    {
        if (callback != null)
            dest[key] = callback;
        if (callback == null && dest.ContainsKey(key))
            dest.TryRemove(key, out _);
    }

    public void Action(TInput input)
    {
        _ = ActionAsync(input);
    }

    public async Task ActionAsync(TInput input)
    {
        try
        {
            beforeCallbacks?.Invoke(input);
        }
        catch (Exception ex)
        {
            logger.Error($"Event {name} Error: {ex}");
        }
        TryInvoke(callbackAny);
        await TryInvokeAsync(callbackAsyncAny);
        if (!callbackUI.IsEmpty || !callbackAsyncUI.IsEmpty)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                TryInvoke(callbackUI);
                await TryInvokeAsync(callbackAsyncUI);
            }
            else
            {
                Dispatcher.UIThread.Post(async () =>
                {
                    TryInvoke(callbackUI);
                    await TryInvokeAsync(callbackAsyncUI);
                });
            }
        }
    }

    private void TryInvoke(
        ConcurrentDictionary<string, Action?> callbacks)
    {
        foreach (var (key, callback) in callbacks)
        {
            try
            {
                callback?.Invoke();
            }
            catch (Exception ex)
            {
                logger.Error($"Event {name} Error at Callback <{key}>: {ex}");
            }
        }
    }

    private async Task TryInvokeAsync(
        ConcurrentDictionary<string, Func<Task>?> callbacks)
    {
        foreach (var (key, callback) in callbacks)
        {
            try
            {
                if (callback == null)
                    continue;
                await callback.Invoke();
            }
            catch (Exception ex)
            {
                logger.Error($"Event {name} Error at Callback <{key}>: {ex}");
            }
        }
    }
}

public class Event(
    StateStore stateStore,
    PlayerCore core)
{
    private static readonly Logger logger = Logger.GetDefault();

    public void Init()
    {
        _ = core.SetAudioEndCallback(OnAudioEnd);
        Task.Factory.StartNew(
            ListenPlayProgress,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        Task.Run(async () =>
        {
            while (true)
            {
                OnInterval300ms.Action();
                await Task.Delay(300);
            }
        });
    }

    private async Task ListenPlayProgress()
    {
        while (true)
        {
            try
            {
                var progress = await core.GetTimeProgressAsync();
                if (progress == null)
                {
                    stateStore.PlayerTotalTimeValue = TimeSpan.Zero;
                    stateStore.PlayerTotalTime = PlayerCore.ProgressZeroTimeStr;
                    stateStore.PlayerCurrentTime = PlayerCore.ProgressZeroTimeStr;
                    stateStore.PlayerProgressPercent = 0;
                }
                else
                {
                    var total = progress.Value.Total;
                    var current = progress.Value.Current;
                    stateStore.PlayerTotalTimeValue = total;
                    stateStore.PlayerCurrentTimeValue = current;
                    stateStore.PlayerTotalTime =
                        PlayerCore.GetProgressTimeStr(total);
                    stateStore.PlayerCurrentTime =
                        PlayerCore.GetProgressTimeStr(current);
                    stateStore.PlayerProgressPercent =
                        current.TotalMilliseconds / total.TotalMilliseconds;
                }
                OnPlayProgressUpdate.Action();
            }
            catch (Exception ex)
            {
                logger.Error($"Event ListenPlayProgress Error: {ex}");
            }
            await Task.Delay(50);
        }
    }

    private void OnAudioEnd()
    {
        logger.Info("Event: Auto go next at audio end.");
        stateStore.IsPlaying = false;
        PlaylistGoNext.Action();
    }

    public EventAction PlaylistGoBack { get; } = new(
        nameof(PlaylistGoBack), beforeCallbacks:
        () => { logger.Info("Event: Playlist go back."); });

    public EventAction PlaylistGoNext { get; } = new(
        nameof(PlaylistGoNext), beforeCallbacks:
        () => { logger.Info("Event: Playlist go next."); });

    public EventAction ChosenMediaCoverUpdate { get; } = new(
        nameof(ChosenMediaCoverUpdate), beforeCallbacks: null);

    public EventAction OnPlayProgressUpdate { get; } = new(
        nameof(OnPlayProgressUpdate), beforeCallbacks: null);

    public EventAction<(double Width, double Height)> OnLyricsWinSizeChange { get; } = new(
        nameof(OnLyricsWinSizeChange), beforeCallbacks: size =>
        {
            stateStore.WinLyricsWidth = (int)size.Width;
            stateStore.WinLyricsHeight = (int)size.Height;
        });

    public EventAction OnWinMainResize { get; } = new(
        nameof(OnWinMainResize), beforeCallbacks: null);

    public EventAction OnPlaylistUpdate { get; } = new(
        nameof(OnPlaylistUpdate), beforeCallbacks: null);

    public EventAction OnInterval300ms { get; } = new(
        nameof(OnInterval300ms), beforeCallbacks: null);

    public EventAction OnPlayingSwitched { get; } = new(
        nameof(OnPlayingSwitched), beforeCallbacks: null);

    public Task PlayerDoPlayAsync()
    {
        if (stateStore.IsPlaying)
            return Task.CompletedTask;
        return PlayerTogglePlayAsync();
    }

    public async Task PlayerTogglePlayAsync()
    {
        if (stateStore.IsPlaying)
        {
            stateStore.IsPlaying = false;
            await core.ToggleMediaPlayingStateAsync();
            return;
        }
        if (!await core.AudioPlayerCanPlayAsync(doLog: true))
        {
            var timeRemain =
                stateStore.PlayerTotalTimeValue - stateStore.PlayerCurrentTimeValue;
            if (timeRemain > TimeSpan.FromMilliseconds(200))
                await SeekByPercentAsync(stateStore.PlayerProgressPercent);
            else
                OnAudioEnd();
            return;
        }
        stateStore.IsPlaying = true;
        await core.ToggleMediaPlayingStateAsync();
    }

    public void ToggleShowPlaylist()
    {
        stateStore.PagePlaylistRequireShown = !stateStore.PagePlaylistRequireShown;
        var size = Win.Main.GetSize();
        if (size == null)
            return;
        var (width, _) = size.Value;
        if (stateStore.PagePlaylistRequireShown)
            width += PlaylistViewModel.DefaultWidth;
        else
            width -= PlaylistViewModel.DefaultWidth;
        Win.Main.Resize(
            width: width,
            height: null);
    }

    public async Task SwitchPlayingAsync(
        PlaylistConfig? playlist,
        SourceItemDisplay? item)
    {
        try
        {
            await DoSwitchPlayingAsync(playlist, item);
        }
        catch (Exception ex)
        {
            logger.Fatal($"SwitchPlaying Error: {ex}");
        }
    }

    private async Task DoSwitchPlayingAsync(
        PlaylistConfig? playlist,
        SourceItemDisplay? item)
    {
        stateStore.ChosenMediaItem?.Active = false;
        stateStore.ChosenMediaPlaylistInfo = playlist;
        item?.Active = true;
        stateStore.ChosenMediaItem = item;
        stateStore.HasMediaItemChosen = item != null;
        if (playlist == null || item == null)
            return;
        logger.Info($"Switching playing item to <{item.SourceItem.Filename}>.");
        var isSameMedia = ReferenceEquals(
            item.SourceItem,
            stateStore.ChosenMediaItem?.SourceItem);
        if (item.IsVideo)
            logger.Info("Media Type: Video.");
        await core.SetMediaAsync(
            playlist.Path,
            item.SourceItem);
        stateStore.IsPlaying = true;
        await core.ToggleMediaPlayingStateAsync();
        var audioAbsPath = Path.Combine(
            playlist.Path,
            item.SourceItem.RelativePath);
        stateStore.ChosenMediaTitleText = item.SourceItem.Title;
        stateStore.ChosenMediaAuthorText =
            string.IsNullOrWhiteSpace(item.SourceItem.Author)
                ? "Unknown"
                : item.SourceItem.Author;
        stateStore.ChosenMediaShowTitle = !string.IsNullOrWhiteSpace(item.SourceItem.Title);
        var loadSuccess = LoadAudioCover(audioAbsPath);
        if (!loadSuccess && !isSameMedia)
            SetRandomCover();
        ChosenMediaCoverUpdate.Action();
        OnPlayingSwitched.Action();
    }

    private bool LoadAudioCover(string audioAbsPath)
    {
        if (core.TryReadCover(audioAbsPath, out var cover))
        {
            try
            {
                using var stream = new MemoryStream(cover);
                var image = new Bitmap(stream);
                stateStore.ChosenMediaCover = image;
                stateStore.ChosenMediaCoverExist = true;
            }
            catch (Exception ex)
            {
                stateStore.ChosenMediaCover = null;
                stateStore.ChosenMediaCoverExist = false;
                logger.Error($"Load Cover Error: {ex.Message}");
            }
        }
        else
        {
            stateStore.ChosenMediaCover = null;
            stateStore.ChosenMediaCoverExist = false;
        }
        return stateStore.ChosenMediaCoverExist;
    }

    public void SetRandomCover()
    {
        var old = stateStore.RandomCover;
        if (stateStore.ChosenMediaCoverExist)
        {
            stateStore.RandomCover = null;
            old?.Dispose();
            return;
        }
        stateStore.RandomCover = new Bitmap(
            AssetLoader.Open(new Uri(GetRandomCoverPath())));
        old?.Dispose();
    }

    private string GetRandomCoverPath()
    {
        while (true)
        {
            var n = Random.Shared.Next(1, 10);
            if (n == stateStore.RandomCoverLastId)
                continue;
            stateStore.RandomCoverLastId = n;
            return $"avares://sidereflow/Assets/Covers/{n}.jpg";
        }
    }

    public Task SeekByTimeAsync(TimeSpan time)
    {
        var total = stateStore.PlayerTotalTimeValue;
        if (total == TimeSpan.Zero)
            return Task.CompletedTask;
        var percent = time / total;
        return SeekByPercentAsync(percent);
    }

    private CancellationTokenSource seekCts = new();
    private readonly Lock seekLock = new();
    private Task? seekTask = null;

    public Task SeekByPercentAsync(double percent)
    {
        Task? newTask;
        lock (seekLock)
        {
            if (!seekCts.IsCancellationRequested)
                seekCts.Cancel();
            var newCts = new CancellationTokenSource();
            seekCts = newCts;
            var oldTask = seekTask;
            // ReSharper disable once MethodSupportsCancellation
            newTask = Task.Run(async () =>
            {
                if (oldTask != null)
                    await oldTask;
                await TryRunSeekAsync(percent, newCts);
                lock (seekLock)
                {
                    newCts.Cancel();
                    newCts.Dispose();
                }
            });
            seekTask = newTask;
        }
        return newTask;
    }

    private async Task TryRunSeekAsync(
        double percent,
        CancellationTokenSource cts)
    {
        try
        {
            if (cts.IsCancellationRequested)
                return;
            if (await core.SeekByPercentAsync(percent, cts.Token))
                return;
            if (cts.IsCancellationRequested)
                return;
            await SwitchPlayingAsync(stateStore.ChosenMediaPlaylistInfo, stateStore.ChosenMediaItem);
            if (cts.IsCancellationRequested)
                return;
            await core.SeekByPercentAsync(percent, cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            logger.Error($"Player Seek Error: {ex}");
        }
    }

    public void WinSpectrumViewerOpen()
    {
        stateStore.WinSpectrumViewerOpened = true;
        Win.Spectrum.Open();
    }

    public void WinSpectrumViewerClose()
    {
        stateStore.WinSpectrumViewerOpened = false;
        Win.Spectrum.Close();
    }

    public void WinSpectrumViewerToggle()
    {
        if (stateStore.WinSpectrumViewerOpened)
            WinSpectrumViewerClose();
        else
            WinSpectrumViewerOpen();
    }
}
