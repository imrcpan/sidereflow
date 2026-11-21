using SidereFlow.MediaSource.Playlist;

namespace SidereFlow.MediaSource.Drivers;

internal class LocalFsDriver(string rootPath) : IDriver
{
    public Task<FsObj[]> ReadDirAsync(string relativePath)
    {
        return Task.FromResult(ReadDir(relativePath));
    }

    public FsObj[] ReadDir(string relativePath)
    {
        var dirpath = Path.Combine(rootPath, relativePath);
        var directories = Directory.GetDirectories(dirpath);
        var files = Directory.GetFiles(dirpath);
        var results = new FsObj[directories.Length + files.Length];
        for (var i = 0; i < directories.Length; i++)
        {
            results[i] = new FsObj(
                IsDir: true,
                Name: Path.GetFileName(directories[i]));
        }
        for (var i = 0; i < files.Length; i++)
        {
            results[directories.Length + i] = new FsObj(
                IsDir: false,
                Name: Path.GetFileName(files[i]));
        }
        return results;
    }

    public Task<long> GetFileSizeAsync(string relativePath)
    {
        return Task.FromResult(GetFileSize(relativePath));
    }

    public long GetFileSize(string relativePath)
    {
        var filepath = Path.Combine(rootPath, relativePath);
        var file = new FileInfo(filepath);
        return file.Length;
    }

    public async Task ReadFileAsync(string relativePath, long offset, int length, Memory<byte> buffer)
    {
        var filepath = Path.Combine(rootPath, relativePath);
        await using var stream = new FileStream(filepath,
            FileMode.Open, FileAccess.Read, FileShare.Read, length,
            FileOptions.Asynchronous);
        stream.Seek(offset, SeekOrigin.Begin);
        var bytesRead = await stream.ReadAsync(buffer);
        if (bytesRead < length)
            throw new EndOfStreamException(
                $"Reached end of stream before reading {length} bytes. Only {bytesRead} bytes were read.");
    }

    public void ReadFile(string relativePath, long offset, int length, Span<byte> buffer)
    {
        var filepath = Path.Combine(rootPath, relativePath);
        using var stream = new FileStream(filepath,
            FileMode.Open, FileAccess.Read, FileShare.Read);
        stream.Seek(offset, SeekOrigin.Begin);
        var bytesRead = stream.Read(buffer);
        if (bytesRead < length)
            throw new EndOfStreamException(
                $"Reached end of stream before reading {length} bytes. Only {bytesRead} bytes were read.");
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
    }
}
