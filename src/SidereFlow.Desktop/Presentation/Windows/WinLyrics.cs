using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Services;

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
        Opened += (_, _) => ReassertTopmost();
        Deactivated += (_, _) => ReassertTopmost();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty && IsVisible)
                ReassertTopmost();
        };
    }

    /// <summary>
    /// Window managers may drop or reorder the topmost state after hide/show,
    /// focus changes or when other windows activate, so toggle it again.
    /// </summary>
    public void ReassertTopmost()
    {
        if (!IsVisible)
            return;
        Topmost = false;
        Topmost = true;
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
        Service.Instance.Event.OnLyricsWinSizeChange.Action((width, height));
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

    public void PlaylistGoBack()
    {
        Service.Instance.Event.PlaylistGoBack.Action();
    }

    public Task PlayerTogglePlay()
    {
        return Service.Instance.Event.PlayerTogglePlayAsync();
    }

    public void PlaylistGoNext()
    {
        Service.Instance.Event.PlaylistGoNext.Action();
    }

    public void OpenLyricsSetting()
    {
    }
}
