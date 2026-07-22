using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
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
        stateStore.WinLyricsRequireShown = !stateStore.WinLyricsRequireShown;
        if (stateStore.WinLyricsRequireShown)
            Win.Lyrics.Open();
        else
            Win.Lyrics.Close();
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

    public Dictionary<string, Action?> PlayProgressUpdateCallbacks = [];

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
                foreach (var (key, callback) in PlayProgressUpdateCallbacks)
                {
                    try
                    {
                        callback?.Invoke();
                    }
                    catch (Exception ex)
                    {
                        logger.Error(
                            $"PlayProgressUpdateCallbacks Error at <{key}>: {ex.Message}");
                    }
                }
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

    public Dictionary<string, Action<double, double>?> WinMainResizeCallbacks { get; } = [];

    public void SeekByPercent(double percent)
    {
        core.SeekByPercent(percent, out var playerRequireReset);
        if (!playerRequireReset)
            return;
        SwitchPlaying(playlistStore.ChosenMediaItem);
        core.SeekByPercent(percent, out _);
    }
}
