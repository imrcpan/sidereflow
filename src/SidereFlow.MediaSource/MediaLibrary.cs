using SidereFlow.Infra.Logging;
using SidereFlow.MediaSource.Playlist;
using SidereFlow.MediaSource.Types;

namespace SidereFlow.MediaSource;

public class MediaLibrary(string dbFilePath)
{
    private static readonly Logger logger = Logger.GetDefault();

    private readonly PlaylistManager playlists = new(dbFilePath);

    public static string NewPlaylistId()
    {
        return PlaylistManager.NewPlaylistId();
    }

    private readonly TaskCompletionSource<bool> initTcs = new();

    public async Task InitAsync()
    {
        await playlists.InitAsync();
        await playlists.SyncConfigAsync();
        initTcs.SetResult(true);
    }

    public Task InitCompleteAsync()
    {
        return initTcs.Task;
    }

    public async Task AddDevConfigAsync()
    {
        const string playlistEnv = "DEV_TEST_PLAYLIST_PATH";
        const string playlistDefault = "D:\\Music\\Music Dev Test";
        var envValue = Environment.GetEnvironmentVariable(playlistEnv);
        if (envValue == null || string.IsNullOrWhiteSpace(envValue))
            envValue = playlistDefault;
        await PlaylistAddOrUpdateAsync(new PlaylistConfig()
        {
            Id = "playlist.test",
            DriverType = PlaylistDriverType.LocalFs,
            Name = "Test Playlist",
            Description = "This is a playlist for test. Should only exist under debug build.",
            Path = envValue,
            CreateTimeUtc = DateTimeOffset.UtcNow,
            EditTimeUtc = DateTimeOffset.UtcNow,
        });
        await PlaylistAddOrUpdateAsync(new PlaylistConfig()
        {
            Id = "playlist.fake_path",
            DriverType = PlaylistDriverType.LocalFs,
            Name = "Fake Path",
            Description = "This is a playlist for test. Should only exist under debug build.",
            Path = @"C:\<>|?*""",
            CreateTimeUtc = DateTimeOffset.UtcNow,
            EditTimeUtc = DateTimeOffset.UtcNow,
        });
    }

    public bool PlaylistNameExist(string name)
    {
        return playlists.Configs.Any(x => x.Name == name);
    }

    public Task PlaylistAddOrUpdateAsync(PlaylistConfig config)
    {
        return playlists.AddOrUpdateAsync(config);
    }

    public Task PlaylistOrderAsync(List<string> newConfigs)
    {
        return playlists.OrderAsync(newConfigs);
    }

    public Task PlaylistDeleteAsync(string id)
    {
        return playlists.DeleteAsync(id);
    }

    public List<PlaylistConfig> PlaylistConfigs => playlists.Configs;
    public Dictionary<string, PlaylistLoader> PlaylistLoaders => playlists.Loaders;
}
