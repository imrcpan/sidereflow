using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal enum AudioOutputState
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

    private AudioOutputState state = AudioOutputState.Created;

    public PcmFormat OutputFormat => core.OutputPcmFormat;
    public bool IsEndOfStream => core.IsEndOfStream;
    public bool HasBufferedAudio => core.HasBufferedAudio;

    private Task? taskPullAudio = null;
    private readonly CancellationTokenSource cts = new();

    public AudioOutput(PcmFormat desiredFormat, AudioOutputOptions options)
    {
        core = new AudioOutputCore(desiredFormat, options);
        bytesPerMs = OutputFormat.BytesPerMs;
    }

    public AudioOutputState State => state;

    public void SetPcmProvider(IPcmProvider provider) => core.SetPcmProvider(provider);

    public void Start()
    {
        ThrowIfDisposed();
        ThrowIfStopped();

        if (taskPullAudio == null)
            taskPullAudio = TaskPullAudio();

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

    private bool pullingPause = false;
    private readonly AutoResetEvent pullingPausedEvent = new(false);
    private CancellationTokenSource pullingPauseCts = new();

    private async Task TaskPullAudio()
    {
        var token = cts.Token;
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            token, pullingPauseCts.Token);
        while (true)
        {
            if (token.IsCancellationRequested)
                break;
            if (!pullingPause)
            {
                pullingPausedEvent.Reset();
                if (!core.FillOutputBuffer())
                    break;
            }
            if (pullingPause)
                pullingPausedEvent.Set();
            if (linkedCts.IsCancellationRequested)
            {
                pullingPauseCts = new CancellationTokenSource();
                linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    token, pullingPauseCts.Token);
                continue;
            }
            await Task.Delay(20, linkedCts.Token);
        }
        OnAudioEnd();
    }

    public void PullingPause()
    {
        pullingPause = true;
        pullingPauseCts.Cancel();
        pullingPausedEvent.WaitOne();
    }

    public void PullingContinue()
    {
        pullingPause = false;
    }

    private void OnAudioEnd()
    {
        Stop();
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

        core.Dispose();
        taskPullAudio?.Wait();
        taskPullAudio = null;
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
