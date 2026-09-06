using SidereFlow.MediaLibrary.Playlist;

namespace SidereFlow.MediaLibrary.Drivers;

internal readonly record struct FsObj(
    bool IsDir,
    string Name)
{
}

internal interface IDriver : IDisposable
{
    public Task<FsObj[]> ReadDirAsync(string relativePath);
    public FsObj[] ReadDir(string relativePath);

    public Task<long> GetFileSizeAsync(string relativePath);
    public long GetFileSize(string relativePath);

    public Task ReadFileAsync(
        string relativePath,
        long offset, int length,
        Memory<byte> buffer);

    public void ReadFile(
        string relativePath,
        long offset, int length,
        Span<byte> buffer);
}
