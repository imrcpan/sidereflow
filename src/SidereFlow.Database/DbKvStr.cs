using Dapper;
using Microsoft.Data.Sqlite;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Database;

public partial class DbKvStrModel
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

public class DbKvStr(string filepath, string table)
{
    private static readonly Logger logger = Logger.GetDefault();

    private readonly string connString =
        $"Data Source={filepath};Cache=Shared;";

    private readonly string sqlCreateTable = $@"
        CREATE TABLE IF NOT EXISTS {table} (
            data_k TEXT PRIMARY KEY,
            data_v TEXT NOT NULL
        )";

    public SqliteConnection? CreateConnection()
    {
        try
        {
            return new SqliteConnection(connString);
        }
        catch (Exception ex)
        {
            logger.Panic($"Database error when connecting <{filepath}>.",
                ex.ToString());
            return null;
        }
    }

    private static readonly HashSet<string> initialized = [];

    public Task<bool> InitAsync(SqliteConnection? conn = null)
    {
        if (!initialized.Add(table))
            return Task.FromResult(true);
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                await _conn.ExecuteAsync("PRAGMA journal_mode=WAL;");
                await _conn.ExecuteAsync("PRAGMA synchronous=NORMAL;");
                await _conn.ExecuteAsync(sqlCreateTable);
                return true;
            },
            valueFailed: false,
            conn: conn);
    }

    private readonly string sqlInsert = $@"
        INSERT INTO {table} (data_k, data_v) 
        VALUES (@Key, @Value)
        ";

    public Task<int> InsertAsync(
        DbKvStrModel data,
        SqliteConnection? conn = null)
    {
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                return await _conn.ExecuteAsync(sqlInsert, data);
            },
            valueFailed: 0,
            conn: conn);
    }

    private readonly string sqlInsertOrIgnore = $@"
        INSERT OR IGNORE INTO {table} (data_k, data_v) 
        VALUES (@Key, @Value)
        ";

    public Task<int> InsertOrIgnoreAsync(
        DbKvStrModel data,
        SqliteConnection? conn = null)
    {
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                return await _conn.ExecuteAsync(sqlInsertOrIgnore, data);
            },
            valueFailed: 0,
            conn: conn);
    }

    private readonly string sqlInsertOrUpdate = $@"
        INSERT INTO {table} (data_k, data_v) 
        VALUES (@Key, @Value)
        ON CONFLICT(data_k) DO UPDATE SET data_v = excluded.data_v;
        ";

    public Task<int> InsertOrUpdateAsync(
        DbKvStrModel data,
        SqliteConnection? conn = null)
    {
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                return await _conn.ExecuteAsync(sqlInsertOrUpdate, data);
            },
            valueFailed: 0,
            conn: conn);
    }

    private readonly string sqlGetValue = $@"
        SELECT data_v as Value
        FROM {table}
        WHERE data_k = @Key
        ";

    public Task<string?> GetValueAsync(
        string key,
        SqliteConnection? conn = null)
    {
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                return await _conn.QueryFirstOrDefaultAsync<string>(
                    sqlGetValue, new { Key = key });
            },
            valueFailed: null,
            conn: conn);
    }

    private readonly string sqlGetValues = $@"
        SELECT data_k as Key, data_v as Value
        FROM {table}
        WHERE data_k IN @Keys
        ";

    public Task<IEnumerable<DbKvStrModel>> GetValuesAsync(
        IEnumerable<string> keys,
        SqliteConnection? conn = null)
    {
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                return await _conn.QueryAsync<DbKvStrModel>(sqlGetValues,
                    new { Keys = keys });
            },
            valueFailed: [],
            conn: conn);
    }

    private readonly string sqlGetAllKeys = $@"
        SELECT data_k 
        FROM {table}
        ";

    public Task<IEnumerable<string>> GetAllKeysAsync(
        SqliteConnection? conn = null)
    {
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                return await _conn.QueryAsync<string>(sqlGetAllKeys);
            },
            valueFailed: [],
            conn: conn);
    }

    private readonly string sqlGetAllValues = $@"
        SELECT data_k as Key, data_v as Value
        FROM {table}
        ";

    public Task<IEnumerable<DbKvStrModel>> GetAllValuesAsync(
        SqliteConnection? conn = null)
    {
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                return await _conn.QueryAsync<DbKvStrModel>(sqlGetAllValues);
            },
            valueFailed: [],
            conn: conn);
    }

    private readonly string sqlDelete = $@"
        DELETE FROM {table}
        WHERE data_k = @Key
        ";

    public Task<int> DeleteAsync(string key, SqliteConnection? conn = null)
    {
        return SafeInvokeAsync(
            async (_conn) =>
            {
                await _conn.OpenAsync();
                return await _conn.ExecuteAsync(sqlDelete, new { Key = key });
            },
            valueFailed: 0,
            conn: conn);
    }

    private async Task<TReturn> SafeInvokeAsync<TReturn>(
        Func<SqliteConnection, Task<TReturn>> action,
        TReturn valueFailed,
        SqliteConnection? conn = null)
    {
        var ownConn = conn == null;
        SqliteConnection? connection = null;
        try
        {
            connection = conn ?? new SqliteConnection(connString);
            return await action(connection);
        }
        catch (Exception ex)
        {
            logger.Panic(
                msgFull: $"Database error at table <{table}>: {ex.Message}",
                exception: ex.ToString());
        }
        finally
        {
            if (ownConn && connection != null)
                await connection.DisposeAsync();
        }
        return valueFailed;
    }
}
