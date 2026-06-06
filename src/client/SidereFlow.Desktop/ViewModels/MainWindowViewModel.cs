using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SidereFlow.Desktop.ViewModels;

public sealed class PlaylistSummary
{
    public required string Title { get; init; }
    public required string Meta { get; init; }
    public required string Accent { get; init; }
}

public sealed class TrackSummary
{
    public required string Index { get; init; }
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string Duration { get; init; }
    public bool IsPlaying { get; init; }
}

public partial class MainWindowViewModel : ViewModelBase
{
    [ObservableProperty]
    private bool isPlayerPageVisible;

    public string HeaderEyebrow { get; } = "Library";
    public string HeaderTitle { get; } = "Made for late-night listening.";
    public string HeaderSubtitle { get; } = "A calm, dark desktop home with playlists on the left and tracks on the right.";
    public string SearchPlaceholder { get; } = "Search playlists, albums, artists";
    public string FooterNowPlayingTitle { get; } = "Afterglow Avenue";
    public string FooterNowPlayingArtist { get; } = "The Skylines";
    public string FooterTimeCurrent { get; } = "01:24";
    public string FooterTimeTotal { get; } = "04:32";
    public double FooterProgress { get; } = 31;
    public double FooterVolume { get; } = 68;
    public string PlayerPageTitle { get; } = "Afterglow Avenue";
    public string PlayerPageArtist { get; } = "The Skylines";
    public string PlayerPageAlbum { get; } = "Midnight Drive";
    public string PlayerPageDescription { get; } = "A focused full-screen player mockup with artwork, transport controls, and queue details.";

    public bool IsHomePageVisible => !IsPlayerPageVisible;
    public double HomePageOpacity => IsPlayerPageVisible ? 0 : 1;
    public double PlayerPageOpacity => IsPlayerPageVisible ? 1 : 0;

    public IReadOnlyList<PlaylistSummary> Playlists { get; } =
    [
        new PlaylistSummary { Title = "Midnight Drive", Meta = "28 songs", Accent = "#7C8CFF" },
        new PlaylistSummary { Title = "Glass Morning", Meta = "14 songs", Accent = "#5AC8FA" },
        new PlaylistSummary { Title = "Studio Focus", Meta = "42 songs", Accent = "#30D158" },
        new PlaylistSummary { Title = "Quiet Pulse", Meta = "19 songs", Accent = "#BF5AF2" },
        new PlaylistSummary { Title = "Velvet Sunset", Meta = "23 songs", Accent = "#FF9F0A" },
    ];

    public IReadOnlyList<TrackSummary> Tracks { get; } =
    [
        new TrackSummary { Index = "01", Title = "Afterglow Avenue", Artist = "The Skylines", Duration = "4:32", IsPlaying = true },
        new TrackSummary { Index = "02", Title = "Static Hearts", Artist = "Paper Satellites", Duration = "3:48" },
        new TrackSummary { Index = "03", Title = "Rearview Cinema", Artist = "Night Archive", Duration = "5:07" },
        new TrackSummary { Index = "04", Title = "Blue on the Freeway", Artist = "June Harbor", Duration = "4:15" },
        new TrackSummary { Index = "05", Title = "Pastel Signal", Artist = "Luna District", Duration = "3:59" },
        new TrackSummary { Index = "06", Title = "Electric Rain", Artist = "Velvet Youth", Duration = "4:44" },
        new TrackSummary { Index = "07", Title = "Lowlight Polaroid", Artist = "North Arcade", Duration = "3:27" },
        new TrackSummary { Index = "08", Title = "Last Exit Echo", Artist = "Hotel Meridian", Duration = "4:51" },
    ];

    partial void OnIsPlayerPageVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(IsHomePageVisible));
        OnPropertyChanged(nameof(HomePageOpacity));
        OnPropertyChanged(nameof(PlayerPageOpacity));
    }

    [RelayCommand]
    private void ShowPlayerPage()
    {
        IsPlayerPageVisible = true;
    }

    [RelayCommand]
    private void ShowHomePage()
    {
        IsPlayerPageVisible = false;
    }
}
