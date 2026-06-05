using SDL2;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal class AudioOutputCore : IDisposable
{
    private readonly IPcmProvider pcmProvider;
    private readonly uint deviceId;
    private readonly PcmFormat pcmFormat;
    private readonly int bufferSizeBytes;
    private readonly byte[] pullBuffer;
    private readonly AudioBuffer outputBuffer;
    private readonly Lock transitionLock = new();

    private bool disposed;

    public AudioOutputCore(IPcmProvider provider, AudioOutputOptions options)
    {
        try
        {
            pcmProvider = provider;
            pcmFormat = pcmProvider.Format;

            var providerSpec = new SDL.SDL_AudioSpec
            {
                freq = pcmProvider.Format.SampleRate,
                format = AudioSdlUtils.FromPcmSampleFormat(pcmProvider.Format.SampleFormat),
                channels = (byte)pcmProvider.Format.Channels,
                samples = options.DeviceBufferFrames,
                callback = OnAudioCallback,
                userdata = IntPtr.Zero,
            };
            deviceId = SDL.SDL_OpenAudioDevice(options.DeviceName, 0,
                ref providerSpec, out var matchedSpec, 0);

            if (deviceId == 0)
                throw AudioSdlUtils.CreateSdlException("open audio output device");

            var matchedFormat = new PcmFormat(
                matchedSpec.freq,
                matchedSpec.channels,
                AudioSdlUtils.ToPcmSampleFormat(matchedSpec.format));
            if (pcmProvider.Format != matchedFormat)
                throw new ArgumentException(
                    $"PCM provider format mismatched with device. Provider={pcmProvider.Format}, Device={matchedFormat}.");

            var fullPrefetchBlockNum = (long)pcmFormat.SampleRate * options.PrefetchMs / 1000;
            var fullPrefetchBytes = checked((int)(pcmFormat.BlockAlign * fullPrefetchBlockNum));
            bufferSizeBytes = ThrowIfNotAligned(nameof(bufferSizeBytes), fullPrefetchBytes);

            outputBuffer = new AudioBuffer(bufferSizeBytes);
            pullBuffer = new byte[bufferSizeBytes];
        }
        catch
        {
            if (deviceId != 0)
                SDL.SDL_CloseAudioDevice(deviceId);
            throw;
        }
    }

    public PcmFormat PcmFormat => pcmFormat;
    public bool IsEndOfStream => pcmProvider.IsEndOfStream;
    public bool HasBufferedAudio => outputBuffer.HasData;
    public bool Disposed => disposed;

    public void ResumeDevice()
    {
        SDL.SDL_PauseAudioDevice(deviceId, 0);
    }

    public void PauseDevice()
    {
        SDL.SDL_PauseAudioDevice(deviceId, 1);
    }

    public void PauseDeviceAndClearBuffer()
    {
        SDL.SDL_PauseAudioDevice(deviceId, 1);
        lock (transitionLock)
            outputBuffer.Clear();
    }

    public void ClearBuffer()
    {
        lock (transitionLock)
            outputBuffer.Clear();
    }

    public void PauseDeviceClearBufferAndRun(Action action)
    {
        SDL.SDL_PauseAudioDevice(deviceId, 1);

        lock (transitionLock)
        {
            outputBuffer.Clear();
            action();
        }
    }

    // Pull from PCM provider to fill output buffer.
    // Return false only if absolutely no data in both provider and output buffer.
    public bool FillOutputBuffer()
    {
        lock (transitionLock)
        {
            if (outputBuffer.Length >= bufferSizeBytes)
                return true;

            if (pcmProvider.IsEndOfStream)
                return outputBuffer.HasData;

            var bufferRemainSpace = bufferSizeBytes - outputBuffer.Length;
            var maxCanPullBytes = bufferRemainSpace - bufferRemainSpace % pcmFormat.BlockAlign;
            ThrowIfNotAligned(nameof(maxCanPullBytes), maxCanPullBytes);

            var bytesPull = pcmProvider.Read(pullBuffer.AsSpan(0, maxCanPullBytes));
            if (bytesPull > 0)
                outputBuffer.Append(pullBuffer, 0, bytesPull);

            return !pcmProvider.IsEndOfStream || outputBuffer.HasData;
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        SDL.SDL_PauseAudioDevice(deviceId, 1);
        SDL.SDL_CloseAudioDevice(deviceId);
        disposed = true;
        GC.SuppressFinalize(this);
    }

    private int ThrowIfNotAligned(string name, int value)
    {
        if (value <= 0)
            throw new ArgumentException(
                $"Aligned-Required value cannot less than 1. (<{name}={value}> at AudioOutputCore)");
        if (value % pcmFormat.BlockAlign == 0)
            return value;
        throw new ArgumentException($"Value <{name}={value}> at AudioOutputCore is not aligned.");
    }

    private long bytesCommit;

    public ulong BytesCommit => unchecked((ulong)Interlocked.Read(ref bytesCommit));

    public void ResetCommitCount()
    {
        Interlocked.Exchange(ref bytesCommit, 0);
    }

    // Key: Through system device-initiated callback,
    // fill data stream into the system-provided unmanaged heap.
    private void OnAudioCallback(IntPtr userdata, IntPtr stream, int len)
    {
        if (len <= 0)
            return;

        Interlocked.Add(ref bytesCommit, outputBuffer.FillStream(stream, len));
    }
}
