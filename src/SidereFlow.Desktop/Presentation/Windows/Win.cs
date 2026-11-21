using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using SidereFlow.Infra.Performance;

namespace SidereFlow.Desktop.Presentation.Windows;

public static class Win
{
    public static WindowHost<WinPanic> Panic { get; } = new();

    public static WindowHost<WinMain> Main { get; } = new();
    public static WindowHost<WinPlaylist> Playlist { get; } = new();
    public static WindowHost<WinSettings> Settings { get; } = new();
    public static WindowHost<WinLyrics> Lyrics { get; } = new();
    public static WindowHost<WinPerfMeasurer> PerfMeasurer { get; } = new();
    public static WindowHost<WinSpectrum> Spectrum { get; } = new();
    public static WindowHost<WinLogViewer> LogViewer { get; } = new();
    public static WindowHost<WinPlaylistAdd> PlaylistAdd { get; } = new();
    public static WindowHost<WinPlaylistConfig> WinPlaylistConfig { get; } = new();

    public static IWindowHost[] AllNormalWindows =
    [
        Main,
        Playlist,
        Settings,
        Lyrics,
        PerfMeasurer,
        Spectrum,
        LogViewer,
        PlaylistAdd,
        WinPlaylistConfig,
    ];

    public static void CloseAll(bool closePanic = false)
    {
        foreach (var win in AllNormalWindows)
        {
            win.Close();
        }
        if (closePanic)
            Panic.Close();
    }

    public static void AllDisableOpen()
    {
        foreach (var win in AllNormalWindows)
        {
            win.DisableOpen();
        }
    }
}

public interface IWindowHost
{
    public void DisableOpen();
    public void Close();
}

public class WindowHost<T> : IWindowHost where T : Window, new()
{
    private Window? instance = null;

    public bool IsShow { get; private set; } = false;
    public bool IsClose => instance == null;

    private readonly PerfItem perfWinOpen = PerfMeasurer.Get(
        $"SidereFlow.Desktop.{typeof(T).Name}.Open");

    private readonly PerfItem perfWinInit = PerfMeasurer.Get(
        $"SidereFlow.Desktop.{typeof(T).Name}.Init");

    private volatile bool disableOpen = false;

    public void DisableOpen()
    {
        disableOpen = true;
    }

    public void Open()
    {
        if (disableOpen)
            return;
        if (instance == null)
        {
            perfWinInit.Start();
            instance = new T();
            perfWinInit.End();
        }
        perfWinOpen.Start();
        instance.Show();
        instance.Activate();
        IsShow = true;
        perfWinOpen.End();
        if (instance is WinLyrics lyrics)
            lyrics.ReassertTopmost();
        else
            Win.Lyrics.ReassertTopmost();
        if (instance.WindowState == WindowState.Minimized)
        {
            instance.WindowState = WindowState.Normal;
        }
    }

    public void Prepare()
    {
        if (disableOpen)
            return;
        if (instance != null)
            return;
        perfWinInit.Start();
        instance = new T();
        perfWinInit.End();
    }

    public void ReassertTopmost()
    {
        if (instance is WinLyrics lyrics && IsShow)
            lyrics.ReassertTopmost();
    }

    public void Hide()
    {
        if (instance == null)
            return;
        instance.Hide();
        IsShow = false;
    }

    public void Close()
    {
        if (instance == null)
            return;
        instance.Close();
        instance = null;
        IsShow = false;
    }

    public (double Width, double Height)? GetSize()
    {
        if (instance == null)
            return null;
        return (instance.ClientSize.Width, instance.ClientSize.Height);
    }

    public void Resize(double? width, double? height)
    {
        if (instance == null)
            return;
        if (width != null)
            instance.Width = width.Value;
        if (height != null)
            instance.Height = height.Value;
    }

    public void SetPosition(int x, int y)
    {
        if (instance == null)
            return;
        instance.Position = new PixelPoint(x, y);
    }

    public void Minimize()
    {
        instance?.WindowState = WindowState.Minimized;
    }

    private double maximizeRememberWidth = -1;
    private double maximizeRememberHeight = -1;

    public void MaximizeRememberSet(double width, double height)
    {
        maximizeRememberWidth = width;
        maximizeRememberHeight = height;
    }

    public void MaximizeRememberReset()
    {
        maximizeRememberWidth = -1;
        maximizeRememberHeight = -1;
    }

    public void ToggleMaximize()
    {
        if (instance == null)
            return;
        if (instance.WindowState == WindowState.Maximized)
        {
            instance.WindowState = WindowState.Normal;
            var size = GetSize();
            if (maximizeRememberWidth > 0 && maximizeRememberHeight > 0 && size != null)
            {
                if (Math.Abs(size.Value.Width - maximizeRememberWidth) > 5 ||
                    Math.Abs(size.Value.Height - maximizeRememberHeight) > 5)
                    Resize(maximizeRememberWidth, maximizeRememberHeight);
            }
            MaximizeRememberReset();
        }
        else if (instance.WindowState == WindowState.Normal)
        {
            var size = GetSize();
            if (size != null)
                MaximizeRememberSet(size.Value.Width, size.Value.Height);
            else
                MaximizeRememberReset();
            instance.WindowState = WindowState.Maximized;
        }
        else
        {
            MaximizeRememberReset();
            instance.WindowState = WindowState.Maximized;
        }
    }
}
