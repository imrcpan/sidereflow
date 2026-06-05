using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace SidereFlow.Media.FFmpeg;

internal sealed unsafe class FFmpegAudioBuffer : IDisposable
{
    public readonly byte** pointer;
    public readonly int channels;
    public readonly int capacitySamples;
    public readonly AVSampleFormat sampleFormat;
    public int lineSize;
    private bool disposed;
    public bool Disposed => disposed;

    public FFmpegAudioBuffer(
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

        pointer = createdPointer;
        this.channels = channels;
        this.capacitySamples = capacitySamples;
        this.sampleFormat = sampleFormat;
        lineSize = createdLineSize;
    }

    public byte[] CopyToManaged(int sampleCount)
    {
        if (sampleCount <= 0)
            return Array.Empty<byte>();

        var bufferSize = GetBufferSize(sampleCount);
        var managedBuffer = new byte[bufferSize];
        Marshal.Copy((nint)pointer[0], managedBuffer, 0, bufferSize);
        return managedBuffer;
    }

    public int GetBufferSize(int sampleCount)
    {
        var measuredLineSize = 0;
        var size = ffmpeg.av_samples_get_buffer_size(
            &measuredLineSize,
            channels,
            sampleCount,
            sampleFormat,
            1);
        FFmpegError.ThrowIfError(size, "measure audio sample buffer");
        lineSize = measuredLineSize;
        return size;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;

        if (pointer != null)
        {
            if (pointer[0] != null)
                ffmpeg.av_free(pointer[0]);
            var ptr = pointer;
            ffmpeg.av_freep(&ptr);
        }
    }
}
