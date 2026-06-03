using FFmpeg.AutoGen;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal sealed class AudioOutput : IDisposable
{
    private const int DefaultPreferredSampleRate = 48000;
    private const int DefaultPreferredChannels = 2;
    private const ushort DefaultDeviceBufferFrames = 4096;
    private const int DefaultTargetBufferMilliseconds = 120;
    private const int DefaultPollMilliseconds = 8;

    private readonly Lock stateLock = new();
    private readonly AudioOutputCore core;

    private AudioOutputState state = AudioOutputState.Created;

    public AudioOutput(
        string filepath,
        int preferredSampleRate = DefaultPreferredSampleRate,
        int preferredChannels = DefaultPreferredChannels,
        AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,
        ushort deviceBufferFrames = DefaultDeviceBufferFrames,
        int targetBufferMilliseconds = DefaultTargetBufferMilliseconds,
        string? ffmpegRootPath = null,
        string? deviceName = null)
        : this(
            filepath,
            new AudioOutputOptions
            {
                PreferredSampleRate = preferredSampleRate,
                PreferredChannels = preferredChannels,
                OutputSampleFormat = outputSampleFormat,
                DeviceBufferFrames = deviceBufferFrames,
                TargetBufferMilliseconds = targetBufferMilliseconds,
                FFmpegRootPath = ffmpegRootPath,
                DeviceName = deviceName,
            })
    {
    }

    public AudioOutput(string filepath, AudioOutputOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filepath);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        core = new AudioOutputCore(filepath, options);
    }

    public AudioDecoderOutputFormat OutputFormat => core.OutputFormat;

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

    public static AudioDecoderOutputFormat GetPreferredFormat(
        int sampleRate = DefaultPreferredSampleRate,
        int channels = DefaultPreferredChannels,
        AVSampleFormat sampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (channels <= 0 || channels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(channels));

        var bytesPerSample = SdlAudioInterop.GetBytesPerSample(sampleFormat);
        _ = SdlAudioInterop.GetSdlAudioFormat(sampleFormat);

        return new AudioDecoderOutputFormat(sampleRate, channels, sampleFormat, bytesPerSample);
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
