using System.Runtime.InteropServices;

namespace SidereFlow.Media.Output;

internal sealed class AudioBuffer(int capacity)
{
    private readonly Lock lockObj = new();

    private readonly byte[] buffer = new byte[capacity];

    private int offset;
    private int length;

    public int Length
    {
        get
        {
            lock (lockObj)
                return length;
        }
    }

    public bool HasData
    {
        get
        {
            lock (lockObj)
                return length > 0;
        }
    }

    public void Append(byte[] source, int sourceOffset, int count)
    {
        lock (lockObj)
        {
            if (count > buffer.Length - length)
                throw new InvalidOperationException("Audio buffer overflow but AudioOutputCore should prevent this.");

            var writePos = (offset + length) % buffer.Length;
            var firstPart = Math.Min(count, buffer.Length - writePos);
            source.AsSpan(sourceOffset, firstPart)
                .CopyTo(buffer.AsSpan(writePos, firstPart));
            if (firstPart < count)
                source.AsSpan(sourceOffset + firstPart, count - firstPart)
                    .CopyTo(buffer.AsSpan(0, count - firstPart));
            length += count;
        }
    }

    public unsafe int FillStream(IntPtr dest, int requestedBytes)
    {
        lock (lockObj)
        {
            var copied = 0;

            if (length > 0)
            {
                copied = Math.Min(requestedBytes, length);
                var firstPart = Math.Min(copied, buffer.Length - offset);
                Marshal.Copy(buffer, offset, dest, firstPart);
                if (firstPart < copied)
                    Marshal.Copy(buffer, 0, dest + firstPart, copied - firstPart);
                offset = (offset + copied) % buffer.Length;
                length -= copied;
            }

            var remaining = requestedBytes - copied;
            if (remaining > 0)
                NativeMemory.Clear((void*)(dest + copied), (nuint)remaining);

            return copied;
        }
    }

    public void Clear()
    {
        lock (lockObj)
        {
            offset = 0;
            length = 0;
        }
    }
}
