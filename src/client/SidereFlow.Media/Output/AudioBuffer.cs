using System.Runtime.InteropServices;

namespace SidereFlow.Media.Output;

/// <summary>
/// 线程安全的环形音频缓冲区。
///
/// 借鉴了"环形缓冲区"的经典双游标设计：
/// - 生产者（解码线程）通过 <see cref="Append"/> 在尾部追加 PCM 数据。
/// - 消费者（SDL 回调线程）通过 <see cref="FillStream"/> 从头部拉取数据。
/// - 数据不足时自动用静音补齐，避免爆音。
///
/// 内部锁保护所有读写操作，可安全用于多线程生产者-消费者场景。
/// </summary>
internal sealed class AudioBuffer
{
    private readonly object lockObj = new();

    // 缓冲区下限容量：首次分配和扩容时不低于此值，避免高频小容量扩容。
    private readonly int minimumCapacity;

    // 实际存储 PCM 数据的字节数组。
    private byte[] buffer = [];

    // 有效数据在 buffer 中的起始偏移。
    private int offset;

    // 有效数据长度（字节数）。
    private int length;

    // 静音缓冲区：按需增长，用于不足数据补齐。
    private byte[] silence = [];

    internal AudioBuffer(int minimumCapacity)
    {
        this.minimumCapacity = minimumCapacity;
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
            // 确保尾部有足够空间。
            EnsureCapacity(count);

            // 拷贝到当前有效区尾部。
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
    /// 确保缓冲至少还能再写入 additionalBytes 个字节。
    /// </summary>
    private void EnsureCapacity(int additionalBytes)
    {
        var requiredBytes = checked(length + additionalBytes);
        var tailCapacity = buffer.Length - (offset + length);

        // 尾部空间足够，无需调整。
        if (tailCapacity >= additionalBytes)
            return;

        // 总容量够但空间不连续：将有效数据整体搬到开头。
        if (requiredBytes <= buffer.Length)
        {
            if (length > 0)
                Buffer.BlockCopy(buffer, offset, buffer, 0, length);
            offset = 0;
            return;
        }

        // 容量不足，分配新数组。
        // 策略：翻倍增长，并以下限容量为底，减少频繁扩容。
        var newCapacity = buffer.Length == 0
            ? Math.Max(requiredBytes, minimumCapacity)
            : Math.Max(requiredBytes, Math.Max(buffer.Length * 2, minimumCapacity));

        var newBuffer = new byte[newCapacity];
        if (length > 0)
            Buffer.BlockCopy(buffer, offset, newBuffer, 0, length);
        buffer = newBuffer;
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
