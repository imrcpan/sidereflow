namespace SidereFlow.MediaSource.Drivers;

internal class SmbDriver : IDriver
{
    public Task<FsObj[]> ReadDirAsync(string relativePath)
    {
        throw new NotImplementedException();
    }

    public FsObj[] ReadDir(string relativePath)
    {
        throw new NotImplementedException();
    }

    public Task<long> GetFileSizeAsync(string relativePath)
    {
        throw new NotImplementedException();
    }

    public long GetFileSize(string relativePath)
    {
        throw new NotImplementedException();
    }

    public Task ReadFileAsync(string relativePath, long offset, int length, Memory<byte> buffer)
    {
        throw new NotImplementedException();
    }

    public void ReadFile(string relativePath, long offset, int length, Span<byte> buffer)
    {
        throw new NotImplementedException();
    }

    public void Dispose()
    {
        throw new NotImplementedException();
    }
}
