using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal sealed class AudioOutput : IDisposable
{
    private const int DefaultTargetBufferMilliseconds = 120;
    private const ushort DefaultDeviceBufferFrames = 4096;
    private const int DefaultPollMilliseconds = 8;

    private readonly Lock stateLock = new();
    private readonly AudioOutputCore core;

    private AudioOutputState state = AudioOutputState.Created;

    public AudioOutput(IPcmProvider provider)
        : this(
            provider,
            new AudioOutputOptions
            {
                DeviceBufferFrames = DefaultDeviceBufferFrames,
                TargetBufferMilliseconds = DefaultTargetBufferMilliseconds,
            })
    {
    }

    public AudioOutput(IPcmProvider provider, AudioOutputOptions options)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        core = new AudioOutputCore(provider, options);
    }

    public PcmFormat OutputFormat => core.OutputFormat;

    public bool IsEndOfStream => core.IsEndOfStream;

    public bool HasBufferedAudio => core.HasBufferedAudio;

    public AudioOutputState State
    {
        get
        {
            lock (stateLock)
                return state;
        }
    }

    public void Start()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();

            if (state == AudioOutputState.Playing)
                return;

            core.ResumeDevice();
            state = AudioOutputState.Playing;
        }
    }

    public void Pause()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();

            if (state is AudioOutputState.Created or AudioOutputState.Paused or AudioOutputState.Stopped)
                return;

            core.PauseDevice();
            state = AudioOutputState.Paused;
        }
    }

    public void Stop()
    {
        lock (stateLock)
        {
            if (state is AudioOutputState.Disposed or AudioOutputState.Stopped)
                return;

            state = AudioOutputState.Stopped;
        }

        core.ClearBufferAndPauseDevice();
    }

    public bool PumpOnce()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();
        }

        return core.PumpOnce();
    }

    public void PlayToEnd(CancellationToken cancellationToken = default)
    {
        Start();

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!PumpOnce())
                    break;

                Thread.Sleep(DefaultPollMilliseconds);
            }

            PauseIfActive();
        }
        catch
        {
            PauseIfActive();
            throw;
        }
    }

    public Task PlayToEndAsync(CancellationToken cancellationToken = default)
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();
        }

        return Task.Run(() => PlayToEnd(cancellationToken), cancellationToken);
    }

    public void Dispose()
    {
        lock (stateLock)
        {
            if (state == AudioOutputState.Disposed)
                return;

            state = AudioOutputState.Disposed;
        }

        core.Dispose();
        GC.SuppressFinalize(this);
    }

    public static PcmFormat GetPreferredFormat(
        int sampleRate = 48000,
        int channels = 2,
        PcmSampleFormat sampleFormat = PcmSampleFormat.S16)
    {
        var format = new PcmFormat(sampleRate, channels, sampleFormat);
        format.Validate();
        _ = SdlAudioInterop.GetSdlAudioFormat(sampleFormat);
        return format;
    }

    private void PauseIfActive()
    {
        lock (stateLock)
        {
            if (state is AudioOutputState.Disposed or AudioOutputState.Stopped)
                return;

            core.PauseDevice();
            state = AudioOutputState.Paused;
        }
    }

    private void ThrowIfDisposed()
    {
        if (state == AudioOutputState.Disposed)
            throw new ObjectDisposedException(nameof(AudioOutput));
    }

    private void ThrowIfStopped()
    {
        if (state == AudioOutputState.Stopped)
            throw new InvalidOperationException("Audio output has already been stopped.");
    }
}
