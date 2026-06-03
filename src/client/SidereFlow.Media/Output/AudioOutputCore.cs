using FFmpeg.AutoGen;
using SDL2;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

/// <summary>
/// Audio output engine: manages SDL device, decoder, and audio callback.
/// Lifecycle policy (e.g. "stopped is terminal") lives in <see cref="AudioOutput"/>.
/// </summary>
internal sealed class AudioOutputCore : IDisposable
{
    private readonly Lock stateLock = new();
    private readonly SdlAudioContext sdlAudioContext;
    private readonly AudioDecoder decoder;
    private readonly uint deviceId;
    private readonly AudioDecoderOutputFormat outputFormat;
    private readonly int minReadBytes;
    private readonly int targetBufferedBytes;
    private readonly SDL.SDL_AudioCallback audioCallback;
    private readonly AudioBuffer buffer;
    private bool disposed;

    public AudioOutputCore(
        string filepath,
        int preferredSampleRate,
        int preferredChannels,
        AVSampleFormat outputSampleFormat,
        ushort deviceBufferFrames,
        int targetBufferMilliseconds,
        string? ffmpegRootPath,
        string? deviceName)
    {
        var sdlSampleFormat = SdlAudioContext.GetSdlAudioFormat(outputSampleFormat);

        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSampleFormat));

        sdlAudioContext = SdlAudioContext.Acquire();
        audioCallback = OnAudioCallback;

        uint createdDeviceId = 0;
        AudioDecoder? createdDecoder = null;

        try
        {
            var desiredSpec = new SDL.SDL_AudioSpec
            {
                freq = preferredSampleRate,
                format = sdlSampleFormat,
                channels = (byte)preferredChannels,
                samples = deviceBufferFrames,
                callback = audioCallback,
                userdata = IntPtr.Zero,
            };

            createdDeviceId = SDL.SDL_OpenAudioDevice(deviceName!, 0, ref desiredSpec, out var obtainedSpec, 0);
            if (createdDeviceId == 0)
                throw SdlAudioContext.CreateSdlException("open audio output device");

            createdDecoder = new AudioDecoder(
                filepath,
                desiredSpec.freq,
                desiredSpec.channels,
                outputSampleFormat,
                deviceBufferFrames,
                ffmpegRootPath);

            decoder = createdDecoder;
            deviceId = createdDeviceId;

            outputFormat = new AudioDecoderOutputFormat(
                desiredSpec.freq,
                desiredSpec.channels,
                outputSampleFormat,
                bytesPerSample);

            minReadBytes = AlignToBlock(Math.Max(
                outputFormat.BlockAlign,
                checked((int)obtainedSpec.samples * outputFormat.BlockAlign)));

            targetBufferedBytes = AlignToBlock(Math.Max(
                minReadBytes,
                CalculateBufferedBytes(outputFormat, targetBufferMilliseconds)));

            buffer = new AudioBuffer(targetBufferedBytes);
        }
        catch
        {
            createdDecoder?.Dispose();
            if (createdDeviceId != 0)
                SDL.SDL_CloseAudioDevice(createdDeviceId);
            sdlAudioContext.Dispose();
            throw;
        }
    }

    public AudioDecoderOutputFormat OutputFormat => outputFormat;

    public bool IsEndOfStream => decoder.IsEndOfStream;

    public bool HasBufferedAudio
    {
        get
        {
            ThrowIfDisposed();
            return buffer.HasData;
        }
    }

    public void Start()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            SDL.SDL_PauseAudioDevice(deviceId, 0);
        }
    }

    public void Pause()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }
    }

    public void DrainAndPause()
    {
        lock (stateLock)
        {
            if (disposed)
                return;

            buffer.Clear();
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }
    }

    public bool PumpOnce()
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

    public void Dispose()
    {
        if (disposed)
            return;

        lock (stateLock)
        {
            if (disposed)
                return;

            disposed = true;

            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }

        SDL.SDL_CloseAudioDevice(deviceId);
        decoder.Dispose();
        sdlAudioContext.Dispose();
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioOutputCore));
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
}
