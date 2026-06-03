using System.Runtime.InteropServices;

namespace SidereFlow.Media.Output;

/// <summary>
/// 固定容量的线程安全环形缓冲区。
///
/// 容量在构造时确定，等于 <see cref="AudioOutputCore"/> 计算出的 targetBufferedBytes。
/// 生产者（解码线程）通过 <see cref="Append"/> 追加数据，
/// 消费者（SDL 回调线程）通过 <see cref="FillStream"/> 拉取数据。
/// 数据不足时自动用静音补齐。
///
/// 不动态扩容——容量由上游 PumpOnce 的水位检查保证不会溢出。
/// 当尾部空间不足时，将有效数据整体搬移到开头（compact），复用同一块数组。
/// </summary>
internal sealed class AudioBuffer
{
    private readonly object lockObj = new();

    // 固定容量：由构造参数决定，运行期不变。
    private readonly byte[] buffer;

    // 有效数据在 buffer 中的起始偏移。
    private int offset;

    // 有效数据长度（字节数）。
    private int length;

    // 静音缓冲区：按需增长，用于不足数据补齐。
    private byte[] silence = [];

    internal AudioBuffer(int capacity)
    {
        buffer = new byte[capacity];
    }

    /// <summary>
    /// 当前有效数据长度（字节数）。
    /// </summary>
    internal int Length
    {
        get
        {
            lock (lockObj)
                return length;
        }
    }

    /// <summary>
    /// 缓冲中是否有待消费的数据。
    /// </summary>
    internal bool HasData
    {
        get
        {
            lock (lockObj)
                return length > 0;
        }
    }

    /// <summary>
    /// 将解码得到的 PCM 数据追加到缓冲尾部。
    /// </summary>
    internal void Append(byte[] source, int sourceOffset, int count)
    {
        if (count <= 0)
            return;

        lock (lockObj)
        {
            EnsureTailSpace(count);
            source.AsSpan(sourceOffset, count).CopyTo(buffer.AsSpan(offset + length, count));
            length += count;
        }
    }

    /// <summary>
    /// 从缓冲中拉取数据写入原生输出流，不足部分用静音填充。
    /// </summary>
    /// <returns>实际写入的 PCM 数据字节数（不含静音补齐部分）。</returns>
    internal int FillStream(IntPtr dest, int requestedBytes)
    {
        if (requestedBytes <= 0)
            return 0;

        lock (lockObj)
        {
            var copied = 0;

            // 先尽可能从缓冲中消费已有数据。
            if (length > 0)
            {
                copied = Math.Min(requestedBytes, length);
                Marshal.Copy(buffer, offset, dest, copied);
                offset += copied;
                length -= copied;
                if (length == 0)
                    offset = 0;
            }

            // 不足部分用静音补齐。
            var remaining = requestedBytes - copied;
            if (remaining > 0)
            {
                EnsureSilenceCapacity(remaining);
                Marshal.Copy(silence, 0, IntPtr.Add(dest, copied), remaining);
            }

            return copied;
        }
    }

    /// <summary>
    /// 清空缓冲区，丢弃所有未消费数据。
    /// </summary>
    internal void Clear()
    {
        lock (lockObj)
        {
            offset = 0;
            length = 0;
        }
    }

    /// <summary>
    /// 确保尾部有足够连续空间。空间不足时将有效数据搬移到数组开头。
    /// </summary>
    private void EnsureTailSpace(int additionalBytes)
    {
        var tailCapacity = buffer.Length - (offset + length);

        if (tailCapacity >= additionalBytes)
            return;

        // 尾部不够，将有效数据整体搬到开头。
        if (length > 0)
            Buffer.BlockCopy(buffer, offset, buffer, 0, length);
        offset = 0;
    }

    /// <summary>
    /// 确保静音缓冲至少有 requiredBytes 大小。
    /// </summary>
    private void EnsureSilenceCapacity(int requiredBytes)
    {
        if (requiredBytes <= silence.Length)
            return;

        // 新数组默认全 0，正好可作为静音 PCM。
        silence = new byte[requiredBytes];
    }
}
