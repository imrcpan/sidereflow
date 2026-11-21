using System.Runtime.InteropServices;
using SDL2;
using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;
using SidereFlow.Playback.Audio;
using SidereFlow.Playback.Decode;

namespace SidereFlow.Playback.Output;

internal class AudioOutputCore : IDisposable
{
    private AudioEffects? effect;
    private readonly uint deviceId;
    private readonly PcmFormat outputPcmFormat;
    private readonly int bufferSizeBytes;
    private readonly byte[] pullBuffer;
    private readonly AudioOutputBuffer outputBuffer;
    private static readonly Logger logger = Logger.GetDefault();

    private SDL.SDL_AudioCallback? onAudioCallback;
    
    public int OutBufferDataCount => outputBuffer.DataCount;
    public void OutBufferCompleteAppend() => outputBuffer.CompleteAppend();

    public void SetEffectSource(AudioEffects source)
    {
        effect = source;
    }

    public void SetVolumeScaling(double value)
    {
        outputBuffer.ScalingFactor = value;
    }

    public AudioOutputCore(PcmFormat desiredFormat, AudioOutputOptions options)
    {
        try
        {
            onAudioCallback = OnAudioCallback;
            var providerSpec = new SDL.SDL_AudioSpec
            {
                freq = desiredFormat.SampleRate,
                format = AudioSdlUtils.FromPcmSampleFormat(desiredFormat.SampleFormat),
                channels = (byte)desiredFormat.Channels,
                samples = options.DeviceBufferFrames,
                callback = onAudioCallback,
                userdata = IntPtr.Zero,
            };
            // SDL accepts null to select the current default output device.
            deviceId = SDL.SDL_OpenAudioDevice(options.DeviceName!, 0,
                ref providerSpec, out var matchedSpec, 0);

            if (deviceId == 0)
                throw AudioSdlUtils.CreateSdlException("open audio output device");

            var matchedFormat = new PcmFormat(
                matchedSpec.freq,
                matchedSpec.channels,
                AudioSdlUtils.ToPcmSampleFormat(matchedSpec.format));
            outputPcmFormat = matchedFormat;

            var fullPrefetchBlockNum = (long)outputPcmFormat.SampleRate * options.PrefetchMs / 1000;
            var fullPrefetchBytes = checked((int)(outputPcmFormat.BlockAlign * fullPrefetchBlockNum));
            bufferSizeBytes = ThrowIfNotAligned(nameof(bufferSizeBytes), fullPrefetchBytes);

            outputBuffer = new AudioOutputBuffer(bufferSizeBytes, outputPcmFormat, logger);
            pullBuffer = new byte[bufferSizeBytes];
        }
        catch
        {
            if (deviceId != 0)
                SDL.SDL_CloseAudioDevice(deviceId);
            throw;
        }
    }

    public PcmFormat OutputPcmFormat => outputPcmFormat;
    public bool IsEndOfStream => effect?.IsEndOfStream ?? false;
    public bool HasBufferedAudio => outputBuffer.HasData;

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
        outputBuffer.Clear();
    }

    public void ClearBuffer()
    {
        outputBuffer.Clear();
    }

    // Pull from PCM provider to fill output buffer.
    // Return false only if absolutely no data in both provider and output buffer.
    public bool FillOutputBuffer()
    {
        if (effect == null)
            return true;

        if (outputBuffer.DataCount >= outputBuffer.Capacity)
            return true;

        if (effect.IsEndOfStream)
            return outputBuffer.HasData;

        var bufferRemainSpace = outputBuffer.Capacity - outputBuffer.DataCount;
        var maxCanPullBytes = bufferRemainSpace - bufferRemainSpace % outputPcmFormat.BlockAlign;
        ThrowIfNotAligned(nameof(maxCanPullBytes), maxCanPullBytes);

        var bytesPull = effect.ReadAligned(pullBuffer.AsSpan(0, maxCanPullBytes));
        if (bytesPull > 0)
            outputBuffer.AppendAligned(pullBuffer, bytesPull);

        return !effect.IsEndOfStream || outputBuffer.HasData;
    }

    private int disposed;

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;
        SDL.SDL_PauseAudioDevice(deviceId, 1);
        SDL.SDL_CloseAudioDevice(deviceId);
        GC.SuppressFinalize(this);
    }

    private int ThrowIfNotAligned(string name, int value)
    {
        if (value <= 0)
            throw new ArgumentException(
                $"Aligned-Required value cannot less than 1. (<{name}={value}> at AudioOutputCore)");
        if (value % outputPcmFormat.BlockAlign == 0)
            return value;
        throw new ArgumentException($"Value <{name}={value}> at AudioOutputCore is not aligned.");
    }

    private ulong bytesCommit = 0;

    public ulong BytesCommit => bytesCommit;

    public void ResetCommitCount()
    {
        bytesCommit = 0;
    }

    private readonly PerfItem perf = PerfMeasurer.Get(
        "SidereFlow.Playback.Output.OnAudioCallback");

    // Key: Through system device-initiated callback,
    // fill data stream into the system-provided unmanaged heap.
    private void OnAudioCallback(IntPtr userdata, IntPtr stream, int len)
    {
        if (len <= 0)
            return;
        perf.Start();
        bytesCommit += (ulong)outputBuffer.OnDeviceCallback(stream, len);
        perf.End();
    }
}
