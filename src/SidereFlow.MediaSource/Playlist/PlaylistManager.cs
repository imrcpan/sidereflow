using System.Text.Json;
using Microsoft.Data.Sqlite;
using SidereFlow.Database;
using SidereFlow.Infra.Logging;
using SidereFlow.MediaSource.Types;

namespace SidereFlow.MediaSource.Playlist;

internal class PlaylistManager
{
    private static readonly Logger logger = Logger.GetDefault();
    private readonly DbKvStr database;

    public PlaylistManager(string dbFilePath)
    {
        database = new DbKvStr(dbFilePath, "cfg_playlist_v1");
    }

    public static string NewPlaylistId()
    {
        return "playlist." + Guid.CreateVersion7();
    }

    private PlaylistGroup group = new()
    {
        Id = "group",
        Configs = [],
    };

    private List<PlaylistConfig> configs = [];

    private readonly Dictionary<string, PlaylistLoader> loaders = [];

    public List<PlaylistConfig> Configs => configs;
    public Dictionary<string, PlaylistLoader> Loaders => loaders;

    private async Task UpdateLoadersAsync()
    {
        if (group.Configs.Count != configs.Count)
        {
            logger.Fatal("PlaylistManager Error: Data out of sync.");
            await InitAsync();
        }
        foreach (var (key, value) in loaders)
        {
            if (group.Configs.Any(x => x == key))
                continue;
            value.Dispose();
            loaders.Remove(key);
        }
        if (configs.Count == 0)
            return;
        foreach (var config in configs)
        {
            try
            {
                if (loaders.TryGetValue(config.Id, out var loader))
                {
                    loader.UpdateConfig(config);
                    continue;
                }
                loaders[config.Id] = new PlaylistLoader(config);
            }
            catch (Exception ex)
            {
                logger.Error($"Failed to create or update playlist loader: {ex.Message}");
                if (loaders.TryGetValue(config.Id, out var loader))
                    loader.Dispose();
                loaders.Remove(config.Id);
            }
        }
    }

    public async Task InitAsync()
    {
        await using var conn = database.CreateConnection();
        await database.InitAsync(conn);
    }

    public async Task SyncConfigAsync()
    {
        await using var conn = database.CreateConnection();
        if (!await LoadGroupAsync(conn))
        {
            await CreateGroupAsync(conn);
            configs = [];
            return;
        }
        await LoadPlaylistConfigsAsync(conn);
        await UpdateLoadersAsync();
    }

    private async Task<bool> LoadGroupAsync(SqliteConnection? conn)
    {
        var value = await database.GetValueAsync("group", conn);
        if (value == null || string.IsNullOrWhiteSpace(value))
            return false;
        try
        {
            group = JsonSerializer.Deserialize<PlaylistGroup>(value,
                        Types.PlaylistJsonContext.Default.PlaylistGroup)
                    ?? throw new Exception("Json parse error.");
            return true;
        }
        catch (Exception ex)
        {
            logger.Error($"Failed to parse playlist group config json: {ex.Message}");
            logger.Error($"Invalid json: <{value}>.");
            group.Configs = [];
            return false;
        }
    }

    private Task<int> CreateGroupAsync(SqliteConnection? conn)
    {
        group = new PlaylistGroup()
        {
            Id = "group",
            Configs = [],
        };
        return database.InsertOrUpdateAsync(new DbKvStrModel()
        {
            Key = "group",
            Value = JsonSerializer.Serialize(group,
                Types.PlaylistJsonContext.Default.PlaylistGroup),
        }, conn);
    }

    private async Task LoadPlaylistConfigsAsync(SqliteConnection? conn)
    {
        if (group.Configs.Count == 0)
        {
            configs = [];
            return;
        }
        var values = await database.GetAllValuesAsync(conn);
        var _configs = new List<PlaylistConfig>();
        foreach (var kv in values)
        {
            if (!group.Configs.Contains(kv.Key))
                continue;
            try
            {
                var config = JsonSerializer.Deserialize<PlaylistConfig>(kv.Value,
                    Types.PlaylistJsonContext.Default.PlaylistConfig);
                _configs.Add(config ?? throw new Exception("Json parse error."));
            }
            catch (Exception ex)
            {
                logger.Error($"Failed to parse playlist config json: {ex.Message}");
                logger.Error($"Invalid json: <{kv.Value}>.");
            }
        }
        configs = _configs.ToList();
    }

    public async Task AddOrUpdateAsync(PlaylistConfig config)
    {
        if (group.Configs.All(x => x != config.Id))
        {
            group.Configs.Add(config.Id);
            var json = JsonSerializer.Serialize(group,
                Types.PlaylistJsonContext.Default.PlaylistGroup);
            await database.InsertOrUpdateAsync(new DbKvStrModel()
            {
                Key = "group",
                Value = json,
            });
        }
        await AddOrUpdatePlaylistConfigAsync(config);
        await UpdateLoadersAsync();
    }

    public Task OrderAsync(List<string> newConfigs)
    {
        return UpdatePlaylistGroupAsync(new PlaylistGroup()
        {
            Id = "group",
            Configs = newConfigs,
        });
    }

    public async Task DeleteAsync(string id)
    {
        try
        {
            if (group.Configs.Count == 0)
                return;
            group.Configs.Remove(id);
            await UpdatePlaylistGroupAsync(group);
            if (configs.Count == 0)
                return;
            configs = configs.Where(x => x.Id != id).ToList();
            await database.DeleteAsync(id);
        }
        finally
        {
            await UpdateLoadersAsync();
        }
    }

    private async Task UpdatePlaylistGroupAsync(PlaylistGroup newGroup)
    {
        var json = JsonSerializer.Serialize(newGroup,
            Types.PlaylistJsonContext.Default.PlaylistGroup);
        await database.InsertOrUpdateAsync(new DbKvStrModel()
        {
            Key = "group",
            Value = json,
        });
        group = newGroup;
    }

    private async Task AddOrUpdatePlaylistConfigAsync(PlaylistConfig config)
    {
        await database.InsertOrUpdateAsync(new DbKvStrModel()
        {
            Key = config.Id,
            Value = JsonSerializer.Serialize(config,
                Types.PlaylistJsonContext.Default.PlaylistConfig),
        });
        if (configs.Count == 0)
        {
            configs.Add(config);
        }
        else
        {
            var update = false;
            for (var i = 0; i < configs.Count; i++)
            {
                if (configs[i].Id != config.Id)
                    continue;
                configs[i] = config;
                update = true;
                break;
            }
            if (!update)
            {
                configs.Add(config);
            }
        }
    }
}
