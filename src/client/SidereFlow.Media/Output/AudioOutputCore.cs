using SDL2;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal sealed class AudioOutputCore : IDisposable
{
    private readonly Lock lifecycleLock = new();
    private readonly SdlAudioSubsystemLease sdlAudioSubsystemLease;
    private readonly IPcmProvider provider;
    private readonly uint deviceId;
    private readonly PcmFormat outputFormat;
    private readonly int minReadBytes;
    private readonly int targetBufferedBytes;
    private readonly SDL.SDL_AudioCallback audioCallback;
    private readonly AudioBuffer buffer;
    private byte[] readBuffer;

    private bool disposed;

    public AudioOutputCore(IPcmProvider provider, AudioOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        var format = provider.Format;
        format.Validate();
        if (!format.IsInterleaved)
            throw new NotSupportedException("AudioOutput only supports interleaved PcmFormat providers.");

        var sdlSampleFormat = SdlAudioInterop.GetSdlAudioFormat(format.SampleFormat);

        sdlAudioSubsystemLease = SdlAudioSubsystemLease.Acquire();
        audioCallback = OnAudioCallback;

        uint createdDeviceId = 0;

        try
        {
            var desiredSpec = new SDL.SDL_AudioSpec
            {
                freq = format.SampleRate,
                format = sdlSampleFormat,
                channels = (byte)format.Channels,
                samples = options.DeviceBufferFrames,
                callback = audioCallback,
                userdata = IntPtr.Zero,
            };

            createdDeviceId = SDL.SDL_OpenAudioDevice(options.DeviceName!, 0, ref desiredSpec, out var obtainedSpec, 0);
            if (createdDeviceId == 0)
                throw SdlAudioInterop.CreateSdlException("open audio output device");

            var obtainedFormat = new PcmFormat(
                obtainedSpec.freq,
                obtainedSpec.channels,
                SdlAudioInterop.GetPcmSampleFormat(obtainedSpec.format));

            if (obtainedFormat != format)
                throw new NotSupportedException($"Audio device format mismatch. Provider={format}, Device={obtainedFormat}.");

            this.provider = provider;
            deviceId = createdDeviceId;
            outputFormat = format;

            minReadBytes = AlignToBlock(Math.Max(
                outputFormat.BlockAlign,
                checked((int)obtainedSpec.samples * outputFormat.BlockAlign)));

            targetBufferedBytes = AlignToBlock(Math.Max(
                minReadBytes,
                CalculateBufferedBytes(outputFormat, options.TargetBufferMilliseconds)));

            buffer = new AudioBuffer(targetBufferedBytes);
            readBuffer = new byte[targetBufferedBytes];
        }
        catch
        {
            if (createdDeviceId != 0)
                SDL.SDL_CloseAudioDevice(createdDeviceId);
            sdlAudioSubsystemLease.Dispose();
            throw;
        }
    }

    public PcmFormat OutputFormat => outputFormat;

    public bool IsEndOfStream
    {
        get
        {
            lock (lifecycleLock)
            {
                ThrowIfDisposed();
                return provider.IsEndOfStream;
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

            if (provider.IsEndOfStream)
                return buffer.HasData;

            var bytesToRead = AlignToBlock(Math.Max(minReadBytes, targetBufferedBytes - bufferedBytes));
            EnsureReadBuffer(bytesToRead);

            var bytesRead = provider.Read(readBuffer.AsSpan(0, bytesToRead));
            if (bytesRead > 0)
                buffer.Append(readBuffer, 0, bytesRead);

            return !provider.IsEndOfStream || buffer.HasData;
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
        provider.Dispose();
        sdlAudioSubsystemLease.Dispose();
        GC.SuppressFinalize(this);
    }

    private static int CalculateBufferedBytes(PcmFormat format, int milliseconds)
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

    private void EnsureReadBuffer(int requiredBytes)
    {
        if (readBuffer.Length >= requiredBytes)
            return;

        readBuffer = new byte[requiredBytes];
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
