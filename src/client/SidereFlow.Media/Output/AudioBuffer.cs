using System.Runtime.InteropServices;

namespace SidereFlow.Media.Output;

/// <summary>
/// Fixed-capacity thread-safe ring buffer with automatic silence padding on underrun.
/// </summary>
internal sealed class AudioBuffer
{
    private readonly Lock lockObj = new();

    // Fixed capacity — PumpOnce guarantees no overflow.
    private readonly byte[] buffer;

    private int offset;
    private int length;

    public AudioBuffer(int capacity)
    {
        buffer = new byte[capacity];
    }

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
        if (count <= 0)
            return;

        lock (lockObj)
        {
            var writePos = (offset + length) % buffer.Length;
            var firstPart = Math.Min(count, buffer.Length - writePos);
            source.AsSpan(sourceOffset, firstPart).CopyTo(buffer.AsSpan(writePos, firstPart));
            if (firstPart < count)
                source.AsSpan(sourceOffset + firstPart, count - firstPart).CopyTo(buffer.AsSpan(0, count - firstPart));
            length += count;
        }
    }

    /// <summary>
    /// Pull audio from the ring buffer into a native output stream.
    /// Pads remaining bytes with silence (zero-fill) on underrun.
    /// </summary>
    public unsafe int FillStream(IntPtr dest, int requestedBytes)
    {
        if (requestedBytes <= 0)
            return 0;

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
