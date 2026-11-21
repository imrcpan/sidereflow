namespace SidereFlow.MediaSource.Drivers;

internal class HeadReaderStream(
    IDriver driver,
    string relativePath,
    long fileSize) : Stream
{
    private long position = 0;

    public override bool CanRead { get; } = true;
    public override bool CanSeek { get; } = true;
    public override bool CanWrite { get; } = false;
    public override long Length => fileSize;

    public override long Position
    {
        get => position;
        set => position = value;
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (position >= fileSize)
            return 0;
        if (position + count > fileSize - 1)
            count = (int)(fileSize - position);
        driver.ReadFile(relativePath, position, count, buffer.AsSpan(offset, count));
        position += count;
        return count;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => position + offset,
            SeekOrigin.End => fileSize + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, null)
        };
        return position;
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}
