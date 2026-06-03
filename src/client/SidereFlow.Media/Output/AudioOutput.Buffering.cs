using System.Runtime.InteropServices;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal sealed partial class AudioOutput
{
    /// <summary>
    /// 将“目标缓存毫秒数”换算为字节数。
    /// 公式：采样率 × 每帧字节数 × 秒数。
    /// </summary>
    private static int CalculateBufferedBytes(AudioDecoderOutputFormat format, int milliseconds)
    {
        // 先用 long 计算，避免中间乘法在 int 范围内溢出。
        var bytes = (long)format.SampleRate * format.BlockAlign * milliseconds / 1000;

        // 至少保证返回一个 block，避免出现 0 或半帧的无效结果。
        return checked((int)Math.Max(format.BlockAlign, bytes));
    }

    /// <summary>
    /// 将任意字节数向上对齐到完整采样帧边界。
    /// </summary>
    private int AlignToBlock(int value)
    {
        // 计算当前值距离下一个 block 边界差多少。
        var remainder = value % outputFormat.BlockAlign;

        // 本来就对齐好了则直接返回。
        if (remainder == 0)
            return value;

        // 否则向上补齐，确保不会截断半个采样帧。
        return checked(value + outputFormat.BlockAlign - remainder);
    }

    /// <summary>
    /// 将解码得到的 PCM 数据追加到托管缓冲尾部。
    /// </summary>
    private void AppendChunk(byte[] source, int offset, int length)
    {
        // 空块无需处理。
        if (length <= 0)
            return;

        lock (stateLock)
        {
            // 确保尾部有足够空间容纳本次新增数据。
            EnsureBufferCapacity(length);

            // 把新的 PCM 字节拷贝到当前有效区尾部。
            source.AsSpan(offset, length).CopyTo(bufferedAudio.AsSpan(bufferedOffset + bufferedLength, length));

            // 更新有效长度。
            bufferedLength += length;
        }
    }

    /// <summary>
    /// 确保托管缓冲至少还能再写入 additionalBytes 个字节。
    /// </summary>
    private void EnsureBufferCapacity(int additionalBytes)
    {
        // 计算扩容后至少需要的有效容量。
        var requiredBytes = checked(bufferedLength + additionalBytes);

        // 计算当前尾部连续空闲容量。
        var tailCapacity = bufferedAudio.Length - (bufferedOffset + bufferedLength);

        // 如果尾部空间已足够，直接返回。
        if (tailCapacity >= additionalBytes)
            return;

        // 如果整块数组总容量够，只是前面有已消费空间，
        // 那么把有效数据搬到开头即可复用原数组。
        if (requiredBytes <= bufferedAudio.Length)
        {
            if (bufferedLength > 0)
                Buffer.BlockCopy(bufferedAudio, bufferedOffset, bufferedAudio, 0, bufferedLength);

            bufferedOffset = 0;
            return;
        }

        // 如果总容量也不够，就重新分配更大的数组。
        // 策略：新容量至少能容纳 requiredBytes，
        // 同时尽量按“翻倍”或“目标缓冲值”取较大者，减少频繁扩容。
        var newCapacity = bufferedAudio.Length == 0
            ? Math.Max(requiredBytes, targetBufferedBytes)
            : Math.Max(requiredBytes, Math.Max(bufferedAudio.Length * 2, targetBufferedBytes));

        // 分配新数组。
        var newBuffer = new byte[newCapacity];

        // 把现有有效数据搬过去。
        if (bufferedLength > 0)
            Buffer.BlockCopy(bufferedAudio, bufferedOffset, newBuffer, 0, bufferedLength);

        // 切换到新数组，并把有效区重置到从 0 开始。
        bufferedAudio = newBuffer;
        bufferedOffset = 0;
    }

    /// <summary>
    /// 确保静音缓冲至少有 requiredBytes 大小。
    /// </summary>
    private void EnsureSilenceCapacity(int requiredBytes)
    {
        // 够大就不必重复分配。
        if (requiredBytes <= silenceBuffer.Length)
            return;

        // 新数组默认全 0，正好可作为静音 PCM。
        silenceBuffer = new byte[requiredBytes];
    }

    /// <summary>
    /// SDL 音频线程回调：把托管缓冲中的 PCM 写入 SDL 提供的原生输出缓冲区。
    /// </summary>
    private void OnAudioCallback(IntPtr userdata, IntPtr stream, int len)
    {
        // SDL 没请求数据时无需处理。
        if (len <= 0)
            return;

        lock (stateLock)
        {
            // 如果对象已停止或已释放，不再输出真实数据，直接补静音。
            if (disposed || stopped)
            {
                EnsureSilenceCapacity(len);
                Marshal.Copy(silenceBuffer, 0, stream, len);
                return;
            }

            // 记录本次实际写入了多少字节。
            var copiedBytes = 0;

            // 只要本地缓冲里还有数据，就先尽可能拷贝过去。
            if (bufferedLength > 0)
            {
                // 本次最多只能写 len 字节，也不能超过当前缓冲量。
                copiedBytes = Math.Min(len, bufferedLength);

                // 从托管数组复制到 SDL 传入的原生输出缓冲区。
                Marshal.Copy(bufferedAudio, bufferedOffset, stream, copiedBytes);

                // 前移读取游标。
                bufferedOffset += copiedBytes;

                // 减少剩余有效字节数。
                bufferedLength -= copiedBytes;

                // 如果这次恰好把缓存吃空，则把 offset 复位为 0，
                // 方便下次从数组开头重新利用空间。
                if (bufferedLength == 0)
                    bufferedOffset = 0;
            }

            // 计算还缺多少字节。
            var remainingBytes = len - copiedBytes;

            // 如果已经完全填满，本次回调结束。
            if (remainingBytes <= 0)
                return;

            // 缓冲数据不足时，用静音补齐剩余部分，避免爆音/脏数据。
            EnsureSilenceCapacity(remainingBytes);
            Marshal.Copy(silenceBuffer, 0, IntPtr.Add(stream, copiedBytes), remainingBytes);
        }
    }
}
