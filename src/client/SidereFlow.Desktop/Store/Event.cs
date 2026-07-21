using System;
using System.Threading.Tasks;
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
            playlistStore.ChosenMediaItem.SourceItem);
        stateStore.IsPlaying = true;
        core.ToggleAudioPlayerPlaying();
    }

    public Action? UpdateProgressCallback = null;
    public Action? UpdateLyricsCallback = null;

    public async Task ListenPlayProgress()
    {
        while (true)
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
            UpdateProgressCallback?.Invoke();
            UpdateLyricsCallback?.Invoke();
            await Task.Delay(500);
        }
    }
}
