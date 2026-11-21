using System.Threading.Tasks;
using SidereFlow.Database;

namespace SidereFlow.Desktop.Settings;

public class SettingStorage(string dbFilePath)
{
    private readonly DbKvStr db = new(dbFilePath, "cfg_desktop_v1");

    public Task InitAsync() => db.InitAsync();

    public async Task SaveValueAsync(string key, string value)
    {
        await db.InsertOrUpdateAsync(new DbKvStrModel()
        {
            Key = key,
            Value = value,
        });
    }

    public Task<string?> LoadValueAsync(string key)
    {
        return db.GetValueAsync(key);
    }

    public async Task<string> LoadValueAsync(string key, string defaultValue)
    {
        var value = await db.GetValueAsync(key);
        return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
    }
}
