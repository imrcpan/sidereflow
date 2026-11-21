using System.Runtime.InteropServices;
using SidereFlow.Infra.Logging;
using SidereFlow.Playback.Audio;
using SidereFlow.Playback.Decode;

namespace SidereFlow.Playback.Output;

internal class AudioOutputBuffer(int capacity, PcmFormat format, Logger logger)
{
    private readonly Lock lockObj = new();

    private readonly byte[] buffer = new byte[capacity];
    private readonly byte[] tailBuffer = new byte[format.BlockAlign];
    private int tailBufferOffset = 0;
    private int tailBufferBytes = 0;

    private readonly int blockAlign = format.BlockAlign;

    private int offset;
    private int length;

    public int Capacity => capacity;

    public int DataCount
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

    private volatile bool completed = false;

    public void CompleteAppend()
    {
        completed = true;
    }

    // Incoming data must be aligned.
    public void AppendAligned(byte[] source, int count)
    {
        if (completed)
            throw new InvalidOperationException("AudioOutputBuffer is already completed.");
        lock (lockObj)
        {
            if (count > buffer.Length - length)
                throw new InvalidOperationException(
                    "AudioOutputBuffer overflow but outside should prevent this.");
            if (count % blockAlign != 0)
                throw new ArgumentException("AudioOutputBuffer Error: AppendAligned must incoming aligned data.");

            var writePos = (offset + length) % buffer.Length;
            var firstPart = Math.Min(count, buffer.Length - writePos);
            source.AsSpan(0, firstPart)
                .CopyTo(buffer.AsSpan(writePos, firstPart));
            if (firstPart < count)
                source.AsSpan(0 + firstPart, count - firstPart)
                    .CopyTo(buffer.AsSpan(0, count - firstPart));
            length += count;
        }
    }

    // Request pulling data is not aligned.
    // Return num of valid data bytes in all copied bytes. Only for statistics.
    public unsafe int OnDeviceCallback(IntPtr dest, int requestedBytes)
    {
        lock (lockObj)
        {
            var copied = 0;
            try
            {
                var totalHasBytes = tailBufferBytes + length;
                if (totalHasBytes <= 0 || requestedBytes <= 0)
                    return 0;
                if (requestedBytes < tailBufferBytes)
                {
                    Marshal.Copy(tailBuffer, tailBufferOffset, dest, requestedBytes);
                    tailBufferBytes -= requestedBytes;
                    tailBufferOffset += requestedBytes;
                    copied += requestedBytes;
                    return copied;
                }
                if (tailBufferBytes > 0)
                {
                    Marshal.Copy(tailBuffer, tailBufferOffset, dest, tailBufferBytes);
                    copied += tailBufferBytes;
                    tailBufferBytes = 0;
                }
                var remainRequested = requestedBytes - copied;
                if (remainRequested == 0 || length == 0)
                    return copied;
                var unalignedReadBytes = remainRequested % blockAlign;
                var alignedReadBytes = remainRequested - unalignedReadBytes;
                var alignedCopied = Math.Min(alignedReadBytes, length);
                ReadAligned(dest + copied, alignedCopied);
                copied += alignedCopied;
                if (length == 0)
                    return copied;
                if (length < blockAlign)
                {
                    var error = "AudioOutputBuffer Error: Unexpected unaligned memory found. " +
                                $"Align block is {blockAlign} bytes, but buffer remain length is {length} bytes.";
                    logger.Fatal(error);
                    return copied;
                }
                ReadAligned(tailBuffer, blockAlign);
                Marshal.Copy(tailBuffer, 0, dest + copied, unalignedReadBytes);
                tailBufferOffset = unalignedReadBytes;
                tailBufferBytes = blockAlign - unalignedReadBytes;
                copied += unalignedReadBytes;
                return copied;
            }
            finally
            {
                if (copied > requestedBytes)
                {
                    const string error = "AudioDeviceCallback has unexpected memory out-of-bounds access.";
                    logger.Fatal(error);
#if DEBUG
                    throw new MemberAccessException(error);
#endif
                }
                var remaining = requestedBytes - copied;
                if (remaining > 0)
                {
                    NativeMemory.Clear((void*)(dest + copied), (nuint)remaining);
                    if (!completed)
                        FillZeroWarn(remaining);
                }
            }
        }
    }

    private int zeroWarnCount = 0;
    private DateTimeOffset zeroWarnLast = DateTimeOffset.MinValue;

    private void FillZeroWarn(int bytes)
    {
        var current = DateTimeOffset.UtcNow;
        if ((current - zeroWarnLast).TotalSeconds > 6)
        {
            zeroWarnCount = 0;
        }
        if (zeroWarnCount < 3)
        {
            logger.Warn($"AudioOutputBuffer data not enough so fill {bytes} bytes in request with zero.");
            zeroWarnLast = current;
            zeroWarnCount += 1;
        }
    }

    public double ScalingFactor = 1;

    // Must make sure read byte not larger than buffer data length.
    private void ReadAligned(IntPtr dest, int alignedCopied)
    {
        if (alignedCopied > length)
            throw new ArgumentOutOfRangeException(nameof(alignedCopied));
        var firstPart = Math.Min(alignedCopied, buffer.Length - offset);
        PcmUtils.ScalingPcmF32(buffer.AsSpan(offset, firstPart), ScalingFactor);
        Marshal.Copy(buffer, offset, dest, firstPart);
        if (firstPart < alignedCopied)
        {
            PcmUtils.ScalingPcmF32(buffer.AsSpan(0, alignedCopied - firstPart), ScalingFactor);
            Marshal.Copy(buffer, 0, dest + firstPart, alignedCopied - firstPart);
        }
        offset = (offset + alignedCopied) % buffer.Length;
        length -= alignedCopied;
    }

    private void ReadAligned(byte[] dest, int alignedCopied)
    {
        if (alignedCopied > length)
            throw new ArgumentOutOfRangeException(nameof(alignedCopied));
        if (alignedCopied % blockAlign != 0)
            throw new ArgumentException("AudioOutputBuffer Error: ReadAligned must incoming aligned data.");
        var firstPart = Math.Min(alignedCopied, buffer.Length - offset);
        PcmUtils.ScalingPcmF32(buffer.AsSpan(offset, firstPart), ScalingFactor);
        Array.Copy(buffer, offset, dest, 0, firstPart);
        if (firstPart < alignedCopied)
        {
            PcmUtils.ScalingPcmF32(buffer.AsSpan(0, alignedCopied - firstPart), ScalingFactor);
            Array.Copy(buffer, 0, dest, firstPart, alignedCopied - firstPart);
        }
        offset = (offset + alignedCopied) % buffer.Length;
        length -= alignedCopied;
    }

    public void Clear()
    {
        // Do never clear the tail buffer to prevent alignment loss.
        lock (lockObj)
        {
            offset = 0;
            length = 0;
        }
    }
}
