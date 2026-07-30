using System;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Store;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinLyrics : Window
{
    private readonly WinLyricsViewModel model;

    public WinLyrics()
    {
        InitializeComponent();
        model = new WinLyricsViewModel();
        DataContext = model;
        SizeChanged += OnSizeChanged;
    }

    public void OnProgressPointerEntered(object? sender, PointerEventArgs e)
    {
        model.OnHover = true;
    }

    public void OnProgressPointerExited(object? sender, PointerEventArgs e)
    {
        model.OnHover = false;
    }

    protected void OnTitleBarPointerPressed(
        object? sender,
        PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        BeginMoveDrag(e);
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var width = e.NewSize.Width;
        var height = e.NewSize.Height;
        Service.Instance.Event.OnLyricsWinSizeChange(width, height);
    }
}

public partial class WinLyricsViewModel : ViewModelBase
{
    [ObservableProperty] private bool onHover = false;
    public static StateStore StateStore { get; } = Service.Instance.StateStore;

    public void OnWinClose()
    {
        if (Win.Main.IsClose || !Win.Main.IsShow)
            Win.CloseAll();
        else
            Win.Lyrics.Hide();
    }

    public void OpenMainPage()
    {
        Win.Main.Open();
    }

    public void PlayerGoBack()
    {
    }

    public void PlayerTogglePlay()
    {
        Service.Instance.Event.PlayerTogglePlay();
    }

    public void PlayerGoForward()
    {
    }

    public void OpenLyricsSetting()
    {
    }
}
