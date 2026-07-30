using SidereFlow.Infra.Logging;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

public enum AudioOutputState
{
    Created,
    Playing,
    Paused,
    Stopped,
    Disposed,
}

internal class AudioOutputOptions
{
    public required string DeviceName;
    public int PrefetchMs = 500;
    public readonly ushort DeviceBufferFrames = 4096;
}

internal class AudioOutput : IDisposable
{
    private readonly AudioOutputCore core;

    private readonly Logger logger;

    private AudioOutputState state = AudioOutputState.Created;
    public AudioOutputState State => state;

    public PcmFormat OutputFormat => core.OutputPcmFormat;
    public bool IsEndOfStream => core.IsEndOfStream;
    public bool HasBufferedAudio => core.HasBufferedAudio;

    private Thread? threadPullAudio = null;
    private readonly CancellationTokenSource cts = new();

    public AudioOutput(
        PcmFormat desiredFormat,
        AudioOutputOptions options,
        Logger logger)
    {
        this.logger = logger;
        core = new AudioOutputCore(desiredFormat, options, logger);
        bytesPerMs = OutputFormat.BytesPerMs;
    }

    public void SetEffectSource(AudioEffects effects)
        => core.SetEffectSource(effects);

    public void SetVolumeScaling(double value)
        => core.SetVolumeScaling(value);

    public void Start()
    {
        ThrowIfDisposed();
        ThrowIfStopped();

        if (threadPullAudio == null)
        {
            {
                threadPullAudio = new Thread(ThreadPullAudio)
                {
                    IsBackground = true,
                    Priority = ThreadPriority.AboveNormal
                };
            }
            threadPullAudio.Start();
        }

        if (state == AudioOutputState.Playing)
            return;

        core.ResumeDevice();
        state = AudioOutputState.Playing;
    }

    public void Pause()
    {
        ThrowIfDisposed();

        if (state is AudioOutputState.Created or AudioOutputState.Paused or AudioOutputState.Stopped)
            return;

        core.PauseDevice();
        state = AudioOutputState.Paused;
    }

    public void Stop()
    {
        if (state is AudioOutputState.Disposed or AudioOutputState.Stopped)
            return;

        state = AudioOutputState.Stopped;

        core.PauseDeviceAndClearBuffer();
    }

    private volatile bool pullingRequirePause = false;
    private volatile bool pullingAlreadyPaused = false;

    private void ThreadPullAudio()
    {
        try
        {
            var lifetimeToken = cts.Token;
            while (true)
            {
                if (lifetimeToken.IsCancellationRequested)
                    break;
                if (pullingRequirePause)
                {
                    pullingAlreadyPaused = true;
                }
                else
                {
                    pullingAlreadyPaused = false;
                    if (!core.FillOutputBuffer())
                        break;
                }
                Thread.Sleep(10);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            logger.Error($"AudioOutput Exit Pulling with Error: {ex.Message}");
        }
        finally
        {
            _OnAudioEnd();
        }
    }

    public void PullingPause()
    {
        pullingRequirePause = true;
    }

    public bool PullingAlreadyPaused()
    {
        return pullingAlreadyPaused;
    }

    public void PullingContinue()
    {
        pullingRequirePause = false;
    }

    public Action? OnAudioEnd { get; set; }

    private void _OnAudioEnd()
    {
        Stop();
        OnAudioEnd?.Invoke();
    }

    public ulong BytesCommit => core.BytesCommit;

    public void ResetCommitCount() => core.ResetCommitCount();

    private readonly double bytesPerMs;

    public TimeSpan GetDuration()
    {
        var ms = core.BytesCommit / bytesPerMs;
        return TimeSpan.FromMilliseconds(ms);
    }

    public void ClearBuffer() => core.ClearBuffer();

    public void Dispose()
    {
        cts.Cancel();

        if (state == AudioOutputState.Disposed)
            return;
        state = AudioOutputState.Disposed;

        threadPullAudio?.Join();
        threadPullAudio = null;
        core.Dispose();

        GC.SuppressFinalize(this);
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
