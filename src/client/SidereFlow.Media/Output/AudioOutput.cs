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
    public required string? DeviceName;
    public int PrefetchMs = 500;
    public readonly ushort DeviceBufferFrames = 4096;
}

internal class AudioOutput(IPcmProvider provider, AudioOutputOptions options) : IDisposable
{
    private readonly AudioOutputCore core = new(provider, options);

    private readonly Lock stateLock = new();
    private AudioOutputState state = AudioOutputState.Created;

    public PcmFormat OutputFormat => core.PcmFormat;
    public bool IsEndOfStream => core.IsEndOfStream;
    public bool HasBufferedAudio => core.HasBufferedAudio;

    private Task? taskPullAudio = null;
    private readonly CancellationTokenSource cts = new();

    public AudioOutputState State => state;

    public void Start()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();

            if (taskPullAudio == null || taskPullAudio.IsCompleted)
                taskPullAudio = TaskPullAudio();

            pullingPause = false;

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

            pullingPause = true;
            state = AudioOutputState.Stopped;
        }

        core.PauseDeviceAndClearBuffer();
    }

    private volatile bool pullingPause;

    private async Task TaskPullAudio()
    {
        var token = cts.Token;
        try
        {
            while (true)
            {
                if (token.IsCancellationRequested)
                    break;
                if (!pullingPause)
                {
                    if (!core.FillOutputBuffer())
                        break;
                }
                await Task.Delay(20, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }

        if (!token.IsCancellationRequested)
            OnAudioEnd();
    }

    private void OnAudioEnd()
    {
        lock (stateLock)
        {
            if (state is AudioOutputState.Disposed or AudioOutputState.Stopped)
                return;

            pullingPause = true;
            core.PauseDevice();
            state = AudioOutputState.Paused;
        }
    }

    public ulong BytesCommit => core.BytesCommit;

    public void ResetCommitCount() => core.ResetCommitCount();

    public void ClearBuffer() => core.ClearBuffer();

    public void Seek(Action seekAction)
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();

            var shouldResume = state == AudioOutputState.Playing;
            var pullingPauseBeforeSeek = pullingPause;
            var succeeded = false;

            pullingPause = true;
            try
            {
                core.PauseDeviceClearBufferAndRun(seekAction);
                core.ResetCommitCount();
                succeeded = true;
            }
            catch
            {
                if (state == AudioOutputState.Playing)
                    state = AudioOutputState.Paused;
                throw;
            }
            finally
            {
                pullingPause = pullingPauseBeforeSeek;

                if (succeeded && shouldResume)
                    core.ResumeDevice();
            }
        }
    }

    public void PullingPause()
    {
        pullingPause = true;
    }

    public void PullingContinue()
    {
        pullingPause = false;
    }

    public void Dispose()
    {
        cts.Cancel();
        pullingPause = true;
        taskPullAudio?.Wait();
        taskPullAudio = null;

        lock (stateLock)
        {
            if (state == AudioOutputState.Disposed)
                return;

            state = AudioOutputState.Disposed;
        }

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
