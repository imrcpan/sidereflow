using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

namespace SidereFlow.Desktop.Presentation.Windows;

public static class Win
{
    public static WindowHost<WinMain> Main { get; } = new();
    public static WindowHost<WinPlaylist> Playlist { get; } = new();
    public static WindowHost<WinPreferences> Preferences { get; } = new();
    public static WindowHost<WinLyrics> Lyrics { get; } = new();

    public static void CloseAll()
    {
        Preferences.Close();
        Lyrics.Close();
        Playlist.Close();
        Main.Close();
    }
}

public class WindowHost<T> where T : Window, new()
{
    private Window? instance = null;

    public bool IsOpen => instance != null;

    public void Open()
    {
        if (instance == null)
        {
            instance = new T();
            instance.Show();
            return;
        }
        instance.Activate();
    }

    public void Close()
    {
        if (instance == null)
            return;
        instance.Close();
        instance = null;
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

    public void ToggleMaximize()
    {
        if (instance == null)
            return;
        if (instance.WindowState == WindowState.Maximized)
            instance.WindowState = WindowState.Normal;
        else
            instance.WindowState = WindowState.Maximized;
    }
}
