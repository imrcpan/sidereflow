using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using SidereFlow.Infra.Performance;

namespace SidereFlow.Desktop.Presentation.Windows;

public static class Win
{
    public static WindowHost<WinMain> Main { get; } = new();
    public static WindowHost<WinPlaylist> Playlist { get; } = new();
    public static WindowHost<WinSettings> Settings { get; } = new();
    public static WindowHost<WinLyrics> Lyrics { get; } = new();
    public static WindowHost<WinPerfMeasurer> PerfMeasurer { get; } = new();
    public static WindowHost<WinSpectrum> Spectrum { get; } = new();
    public static WindowHost<WinLogViewer> LogViewer { get; } = new();

    public static void CloseAll()
    {
        Main.Close();
        Playlist.Close();
        Settings.Close();
        Lyrics.Close();
        PerfMeasurer.Close();
        Spectrum.Close();
        LogViewer.Close();
    }
}

public class WindowHost<T> where T : Window, new()
{
    private Window? instance = null;

    public bool IsShow { get; private set; } = false;
    public bool IsClose => instance == null;

    private readonly PerfItem perfWinOpen = PerfMeasurer.Get(
        $"SidereFlow.Desktop.{typeof(T).Name}.Open");

    public void Open()
    {
        perfWinOpen.Start();
        if (instance == null)
        {
            instance = new T();
        }
        instance.Show();
        instance.Activate();
        IsShow = true;
        perfWinOpen.End();
    }

    public void Prepare()
    {
        if (instance == null)
        {
            instance = new T();
        }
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
