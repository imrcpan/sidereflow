using SidereFlow.Infra.Logging;
using SidereFlow.MediaLibrary.Playlist;
using SidereFlow.MediaLibrary.Types;

namespace SidereFlow.MediaLibrary;

public class MediaManager(string dbFilePath)
{
    private static readonly Logger logger = Logger.GetDefault();

    private readonly PlaylistManager playlist = new(dbFilePath);

    public static string NewPlaylistId()
    {
        return PlaylistManager.NewPlaylistId();
    }

    private readonly TaskCompletionSource<bool> initTcs = new();

    public async Task InitAsync()
    {
        await playlist.InitAsync();
        await playlist.SyncConfigAsync();
        initTcs.SetResult(true);
    }

    public Task InitCompleteAsync()
    {
        return initTcs.Task;
    }

    public async Task AddTestConfigForDevAsync()
    {
        const string playlistEnv = "DEV_TEST_PLAYLIST_PATH";
        const string playlistDefault = "D:\\Music\\Music Dev Test";
        var envValue = Environment.GetEnvironmentVariable(playlistEnv);
        if (envValue == null || string.IsNullOrWhiteSpace(envValue))
            envValue = playlistDefault;
        await PlaylistAddOrUpdateAsync(new PlaylistConfig()
        {
            Id = "playlist.test",
            Type = PlaylistType.LocalFs,
            Name = "Test Playlist",
            Description = "This is a playlist for test. Should only exist under debug build.",
            Path = envValue,
            CreateTimeUtc = DateTimeOffset.UtcNow,
            EditTimeUtc = DateTimeOffset.UtcNow,
        });
        await PlaylistAddOrUpdateAsync(new PlaylistConfig()
        {
            Id = "playlist.fake_path",
            Type = PlaylistType.LocalFs,
            Name = "Fake Path",
            Description = "This is a playlist for test. Should only exist under debug build.",
            Path = @"C:\<>|?*""",
            CreateTimeUtc = DateTimeOffset.UtcNow,
            EditTimeUtc = DateTimeOffset.UtcNow,
        });
    }

    public bool IsPlaylistNameExist(string name)
    {
        return playlist.Configs.Any(x => x.Name == name);
    }

    public Task PlaylistAddOrUpdateAsync(PlaylistConfig config)
    {
        return playlist.UserAddOrUpdatePlaylistAsync(config);
    }

    public Task PlaylistOrderAsync(List<string> newConfigs)
    {
        return playlist.UserOrderPlaylistAsync(newConfigs);
    }

    public Task PlaylistDeleteAsync(string id)
    {
        return playlist.UserDeletePlaylistAsync(id);
    }

    public List<PlaylistConfig> PlaylistConfigs => playlist.Configs;
    public Dictionary<string, PlaylistLoader> PlaylistLoaders => playlist.Loaders;
}
