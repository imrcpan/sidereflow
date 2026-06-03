using FFmpeg.AutoGen;
using SDL2;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal sealed class AudioOutputCore : IDisposable
{
    private readonly Lock lifecycleLock = new();
    private readonly SdlAudioSubsystemLease sdlAudioSubsystemLease;
    private readonly AudioDecoder decoder;
    private readonly uint deviceId;
    private readonly AudioDecoderOutputFormat outputFormat;
    private readonly int minReadBytes;
    private readonly int targetBufferedBytes;
    private readonly SDL.SDL_AudioCallback audioCallback;
    private readonly AudioBuffer buffer;

    private bool disposed;

    public AudioOutputCore(string filepath, AudioOutputOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filepath);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        var sdlSampleFormat = SdlAudioInterop.GetSdlAudioFormat(options.OutputSampleFormat);
        var bytesPerSample = SdlAudioInterop.GetBytesPerSample(options.OutputSampleFormat);

        sdlAudioSubsystemLease = SdlAudioSubsystemLease.Acquire();
        audioCallback = OnAudioCallback;

        uint createdDeviceId = 0;
        AudioDecoder? createdDecoder = null;

        try
        {
            var desiredSpec = new SDL.SDL_AudioSpec
            {
                freq = options.PreferredSampleRate,
                format = sdlSampleFormat,
                channels = (byte)options.PreferredChannels,
                samples = options.DeviceBufferFrames,
                callback = audioCallback,
                userdata = IntPtr.Zero,
            };

            createdDeviceId = SDL.SDL_OpenAudioDevice(options.DeviceName!, 0, ref desiredSpec, out var obtainedSpec, 0);
            if (createdDeviceId == 0)
                throw SdlAudioInterop.CreateSdlException("open audio output device");

            createdDecoder = new AudioDecoder(
                filepath,
                obtainedSpec.freq,
                obtainedSpec.channels,
                options.OutputSampleFormat,
                obtainedSpec.samples,
                options.FFmpegRootPath);

            decoder = createdDecoder;
            deviceId = createdDeviceId;
            outputFormat = new AudioDecoderOutputFormat(
                obtainedSpec.freq,
                obtainedSpec.channels,
                options.OutputSampleFormat,
                bytesPerSample);

            minReadBytes = AlignToBlock(Math.Max(
                outputFormat.BlockAlign,
                checked((int)obtainedSpec.samples * outputFormat.BlockAlign)));

            targetBufferedBytes = AlignToBlock(Math.Max(
                minReadBytes,
                CalculateBufferedBytes(outputFormat, options.TargetBufferMilliseconds)));

            buffer = new AudioBuffer(targetBufferedBytes);
        }
        catch
        {
            createdDecoder?.Dispose();
            if (createdDeviceId != 0)
                SDL.SDL_CloseAudioDevice(createdDeviceId);
            sdlAudioSubsystemLease.Dispose();
            throw;
        }
    }

    public AudioDecoderOutputFormat OutputFormat => outputFormat;

    public bool IsEndOfStream
    {
        get
        {
            lock (lifecycleLock)
            {
                ThrowIfDisposed();
                return decoder.IsEndOfStream;
            }
        }
    }

    public bool HasBufferedAudio
    {
        get
        {
            lock (lifecycleLock)
            {
                ThrowIfDisposed();
                return buffer.HasData;
            }
        }
    }

    public void ResumeDevice()
    {
        lock (lifecycleLock)
        {
            ThrowIfDisposed();
            SDL.SDL_PauseAudioDevice(deviceId, 0);
        }
    }

    public void PauseDevice()
    {
        lock (lifecycleLock)
        {
            ThrowIfDisposed();
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }
    }

    public void ClearBufferAndPauseDevice()
    {
        lock (lifecycleLock)
        {
            if (disposed)
                return;

            buffer.Clear();
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }
    }

    public bool PumpOnce()
    {
        lock (lifecycleLock)
        {
            ThrowIfDisposed();

            var bufferedBytes = buffer.Length;
            if (bufferedBytes >= targetBufferedBytes)
                return true;

            if (decoder.IsEndOfStream)
                return buffer.HasData;

            var bytesToRead = AlignToBlock(Math.Max(minReadBytes, targetBufferedBytes - bufferedBytes));
            var chunk = decoder.ReadBytes(bytesToRead);

            if (chunk.Length > 0)
                buffer.Append(chunk.Buffer, chunk.Offset, chunk.Length);

            return !chunk.IsEndOfStream || buffer.HasData;
        }
    }

    public void Dispose()
    {
        lock (lifecycleLock)
        {
            if (disposed)
                return;

            disposed = true;
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }

        SDL.SDL_CloseAudioDevice(deviceId);
        decoder.Dispose();
        sdlAudioSubsystemLease.Dispose();
        GC.SuppressFinalize(this);
    }

    private static int CalculateBufferedBytes(AudioDecoderOutputFormat format, int milliseconds)
    {
        var bytes = (long)format.SampleRate * format.BlockAlign * milliseconds / 1000;
        return checked((int)Math.Max(format.BlockAlign, bytes));
    }

    private int AlignToBlock(int value)
    {
        var remainder = value % outputFormat.BlockAlign;
        if (remainder == 0)
            return value;

        return checked(value + outputFormat.BlockAlign - remainder);
    }

    private void OnAudioCallback(IntPtr userdata, IntPtr stream, int len)
    {
        if (len <= 0)
            return;

        buffer.FillStream(stream, len);
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioOutputCore));
    }
}
