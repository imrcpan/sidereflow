namespace SidereFlow.Media.Audio;

internal sealed class AudioDecoderOutBuffer
{
    private byte[] buffer = [];

    private int offset;
    private int length;

    public bool IsEmpty => AvailableBytes == 0;
    public int AvailableBytes => length - offset;

    public int CopyTo(Span<byte> destination)
    {
        if (AvailableBytes <= 0)
            return 0;

        var bytesToCopy = Math.Min(destination.Length, AvailableBytes);
        buffer.AsSpan(offset, bytesToCopy).CopyTo(destination);
        offset += bytesToCopy;

        if (offset >= length)
            Clear();

        return bytesToCopy;
    }

    public void ReplaceWithNew(byte[] source)
    {
        if (source.Length == 0)
        {
            Clear();
            return;
        }

        buffer = source;
        offset = 0;
        length = source.Length;
    }

    public void Clear()
    {
        buffer = [];
        offset = 0;
        length = 0;
    }
}
