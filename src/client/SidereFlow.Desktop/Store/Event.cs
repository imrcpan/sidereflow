using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SidereFlow.Core;
using SidereFlow.Desktop.Presentation.Pages;
using SidereFlow.Desktop.Presentation.Types;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Store;

public class Event(
    StateStore stateStore,
    PlaylistStore playlistStore,
    SFCore core,
    Logger logger)
{
    public void Init()
    {
        core.SetAudioEndCallback(BackendAudioEndCallback);
        Task.Run(ScanChosenPlaylist);
        Task.Factory.StartNew(
            ListenPlayProgress,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        Task.Run(Loop300msCallbacks);
    }

    public void BackendAudioEndCallback()
    {
        stateStore.IsPlaying = false;
    }

    public void PlayerTogglePlay()
    {
        if (stateStore.IsPlaying)
        {
            stateStore.IsPlaying = false;
            core.ToggleAudioPlayerPlaying();
            return;
        }
        if (!core.AudioPlayerCanPlay(doLog: true))
            return;
        stateStore.IsPlaying = true;
        core.ToggleAudioPlayerPlaying();
    }

    public void ToggleShowPlaylist()
    {
        stateStore.PagePlaylistRequireShown = !stateStore.PagePlaylistRequireShown;
        var size = Win.Main.GetSize();
        if (size == null)
            return;
        var (width, _) = size.Value;
        if (stateStore.PagePlaylistRequireShown)
            width = width + PlaylistViewModel.DefaultWidth;
        else
            width = width - PlaylistViewModel.DefaultWidth;
        Win.Main.Resize(
            width: width,
            height: null);
    }

    public void ToggleShowLyrics()
    {
        if (Win.Lyrics.IsShow)
            Win.Lyrics.Hide();
        else
            Win.Lyrics.Open();
    }

    public void ScanChosenPlaylist()
    {
        try
        {
            playlistStore.IsScanning = true;

            const string pathPlaylistDev = "D:\\Music\\Music Dev Test";

            var meta = core.ScanPlaylistDir(
                pathPlaylistDev,
                cacheKey: pathPlaylistDev,
                cacheIgnore: false);

            playlistStore.ChosenPlaylistItems = new SourceItemDisplayGroup(meta.Items);
            playlistStore.ChosenPlaylistTree = meta.Tree;
            var searchItems = playlistStore.ChosenPlaylistItems
                .MediaItems.Select(x => x.SourceItem).ToArray();
            core.PlaylistSearch.Build(searchItems);
        }
        catch (Exception ex)
        {
            logger.Error($"ScanPlaylist Error: {ex.Message}");
            core.PlaylistSearch.Build([]);
        }
        finally
        {
            playlistStore.IsScanning = false;
        }
    }

    public ConcurrentDictionary<string, Action?> ChosenMediaCoverUpdateCallbacks { get; } = [];

    public void SwitchPlaying(SourceItemDisplay? item)
    {
        if (item == null)
        {
            // TODO
            return;
        }
        logger.Info($"Switching playing item to <{item.SourceItem.Filename}>.");
        playlistStore.ChosenMediaItem = item;
        if (item.IsVideo)
        {
            logger.Info("Type: MV.");
            // TODO
            return;
        }
        core.SetAudioPlayer(
            playlistStore.ChosenPlaylistTree.FullPath,
            item.SourceItem);
        stateStore.IsPlaying = true;
        core.ToggleAudioPlayerPlaying();
        var audioAbsPath = Path.Combine(
            playlistStore.ChosenPlaylistTree.FullPath,
            item.SourceItem.RelativePath);
        stateStore.ChosenMediaTitleText = item.SourceItem.Title;
        stateStore.ChosenMediaAuthorText =
            string.IsNullOrWhiteSpace(item.SourceItem.Author)
                ? "Unknown"
                : item.SourceItem.Author;
        stateStore.ChosenMediaShowTitle = !string.IsNullOrWhiteSpace(item.SourceItem.Title);
        LoadAudioCover(audioAbsPath);
        SetRandomCover();
        TryInvokeCallbacks(nameof(ChosenMediaCoverUpdateCallbacks), ChosenMediaCoverUpdateCallbacks);
    }

    private void LoadAudioCover(string audioAbsPath)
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
    }

    private void SetRandomCover()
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

    public ConcurrentDictionary<string, Action?> PlayProgressUpdateCallbacks { get; } = [];

    private async Task ListenPlayProgress()
    {
        while (true)
        {
            try
            {
                var progress = core.GetTimeProgress();
                if (progress == null)
                {
                    stateStore.PlayerTotalTimeValue = TimeSpan.Zero;
                    stateStore.PlayerTotalTime = SFCore.ProgressZeroTimeStr;
                    stateStore.PlayerCurrentTime = SFCore.ProgressZeroTimeStr;
                    stateStore.PlayerProgressPercent = 0;
                }
                else
                {
                    var total = progress.Value.Total;
                    var current = progress.Value.Current;
                    stateStore.PlayerTotalTimeValue = total;
                    stateStore.PlayerTotalTime =
                        SFCore.GetProgressTimeStr(total);
                    stateStore.PlayerCurrentTime =
                        SFCore.GetProgressTimeStr(current);
                    stateStore.PlayerProgressPercent =
                        current.TotalMilliseconds / total.TotalMilliseconds;
                }
                TryInvokeCallbacks(nameof(PlayProgressUpdateCallbacks), PlayProgressUpdateCallbacks);
            }
            catch (Exception ex)
            {
                logger.Error($"Event ListenPlayProgress Error: {ex.Message}");
            }
            await Task.Delay(50);
        }
    }

    public Action? LyricsFontSizeChangeCallback = null;

    public void OnLyricsWinSizeChange(double width, double height)
    {
        stateStore.WinLyricsWidth = (int)width;
        stateStore.WinLyricsHeight = (int)height;
        LyricsFontSizeChangeCallback?.Invoke();
    }

    public ConcurrentDictionary<string, Action?> WinMainResizeCallbacks { get; } = [];

    public void SeekByPercent(double percent)
    {
        core.SeekByPercent(percent, out var playerRequireReset);
        if (!playerRequireReset)
            return;
        SwitchPlaying(playlistStore.ChosenMediaItem);
        core.SeekByPercent(percent, out _);
    }

    public ConcurrentDictionary<string, Action?> Interval300msCallbacks { get; } = [];

    private void Loop300msCallbacks()
    {
        while (true)
        {
            TryInvokeCallbacks(nameof(Interval300msCallbacks), Interval300msCallbacks);
            Thread.Sleep(300);
        }
    }

    private void TryInvokeCallbacks(string name, ConcurrentDictionary<string, Action?> callbacks)
    {
        foreach (var (key, callback) in callbacks)
        {
            try
            {
                callback?.Invoke();
            }
            catch (Exception ex)
            {
                logger.Error($"{name} Error at <{key}>: {ex.Message}");
                logger.Error($"{name} Error at <{key}>: {ex}");
            }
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
