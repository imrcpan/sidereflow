using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace SidereFlow.Playback.Decode;

internal unsafe class FFmpegAudioResult : IDisposable
{
    public readonly byte** ptr;
    public readonly int channels;
    public readonly int capacitySamples;
    public readonly AVSampleFormat sampleFormat;

    public FFmpegAudioResult(
        int channels,
        int capacitySamples,
        AVSampleFormat sampleFormat)
    {
        byte** createdPointer = null;
        var createdLineSize = 0;

        FFmpegError.ThrowIfError(
            ffmpeg.av_samples_alloc_array_and_samples(
                &createdPointer,
                &createdLineSize,
                channels,
                capacitySamples,
                sampleFormat,
                1),
            "allocate audio sample buffer");

        ptr = createdPointer;
        this.channels = channels;
        this.capacitySamples = capacitySamples;
        this.sampleFormat = sampleFormat;
    }

    public byte[] CopyToManaged(int sampleCount)
    {
        if (sampleCount <= 0)
            return [];

        var measuredLineSize = 0;
        var bufferSize = ffmpeg.av_samples_get_buffer_size(
            &measuredLineSize,
            channels,
            sampleCount,
            sampleFormat,
            1);
        FFmpegError.ThrowIfError(bufferSize, "measure audio sample buffer");

        var managedBuffer = new byte[bufferSize];
        Marshal.Copy((nint)ptr[0], managedBuffer, 0, bufferSize);
        return managedBuffer;
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;

        if (ptr != null)
        {
            if (ptr[0] != null)
                ffmpeg.av_free(ptr[0]);
            var _ptr = ptr;
            ffmpeg.av_freep(&_ptr);
        }

        GC.SuppressFinalize(this);
    }
}
