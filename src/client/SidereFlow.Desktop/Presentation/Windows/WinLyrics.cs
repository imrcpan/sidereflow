using System;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Store;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinLyrics : WinBase
{
    private readonly WinLyricsViewModel model;
    
    public WinLyrics()
    {
        InitializeComponent();
        model = new WinLyricsViewModel();
        DataContext = model;
    }

    public void OnProgressPointerEntered(object? sender, PointerEventArgs e)
    {
        model.OnHover = true;
    }

    public void OnProgressPointerExited(object? sender, PointerEventArgs e)
    {
        model.OnHover = false;
    }
}

public partial class WinLyricsViewModel : ViewModelBase
{
    [ObservableProperty] private bool onHover = false;
    public static StateStore StateStore { get; } = Service.Instance.StateStore;
    
    public void OnWinClose()
    {
        Service.Instance.Event.ToggleShowLyrics();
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
