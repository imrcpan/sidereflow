namespace SidereFlow.Playback.Audio;

internal class AudioDecoderOutput
{
    private byte[] buffer = [];

    private int offset;
    private int length;

    public bool IsExhausted => AvailableBytes == 0;
    public int AvailableBytes => length - offset;

    public int CopyTo(Span<byte> dest)
    {
        if (AvailableBytes <= 0)
            return 0;

        var bytesToCopy = Math.Min(dest.Length, AvailableBytes);
        buffer.AsSpan(offset, bytesToCopy).CopyTo(dest);
        offset += bytesToCopy;

        if (offset >= length)
            Clear();

        return bytesToCopy;
    }

    public void ResetTo(byte[] source)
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
