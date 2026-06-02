using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using SDL2;

namespace SidereFlow.Media.Audio;

internal sealed class AudioOutput : IDisposable
{
    private const int DefaultPreferredSampleRate = 48000;
    private const int DefaultPreferredChannels = 2;
    private const ushort DefaultDeviceBufferFrames = 4096;
    private const int DefaultTargetQueueMilliseconds = 120;
    private const int DefaultPollMilliseconds = 8;

    private static readonly object SdlAudioInitLock = new();
    private static int sdlAudioReferenceCount;
    private static bool sdlAudioOwned;

    private readonly object stateLock = new();
    private readonly AudioDecoder decoder;
    private readonly uint deviceId;
    private readonly AudioDecoderOutputFormat outputFormat;
    private readonly int minReadBytes;
    private readonly int targetBufferedBytes;
    private readonly SDL.SDL_AudioCallback audioCallback;

    private byte[] bufferedAudio = [];
    private int bufferedOffset;
    private int bufferedLength;
    private byte[] silenceBuffer = [];
    private bool stopped;
    private bool disposed;

    public AudioOutput(
        string filepath,
        int preferredSampleRate = DefaultPreferredSampleRate,
        int preferredChannels = DefaultPreferredChannels,
        AVSampleFormat outputSampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16,
        ushort deviceBufferFrames = DefaultDeviceBufferFrames,
        int targetQueueMilliseconds = DefaultTargetQueueMilliseconds,
        string? ffmpegRootPath = null,
        string? deviceName = null)
    {
        if (string.IsNullOrWhiteSpace(filepath))
            throw new ArgumentException("File path cannot be empty.", nameof(filepath));

        if (preferredSampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(preferredSampleRate));

        if (preferredChannels <= 0 || preferredChannels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(preferredChannels));

        if (deviceBufferFrames == 0)
            throw new ArgumentOutOfRangeException(nameof(deviceBufferFrames));

        if (targetQueueMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetQueueMilliseconds));

        var sdlSampleFormat = GetSdlAudioFormat(outputSampleFormat);
        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(outputSampleFormat);
        if (bytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputSampleFormat));

        RetainSdlAudioSubsystem();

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
                throw CreateSdlException("open audio output device");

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
            minReadBytes = AlignToBlock(Math.Max(outputFormat.BlockAlign, checked((int)obtainedSpec.samples * outputFormat.BlockAlign)));
            targetBufferedBytes = AlignToBlock(Math.Max(minReadBytes, CalculateBufferedBytes(outputFormat, targetQueueMilliseconds)));
        }
        catch
        {
            createdDecoder?.Dispose();

            if (createdDeviceId != 0)
                SDL.SDL_CloseAudioDevice(createdDeviceId);

            ReleaseSdlAudioSubsystem();
            throw;
        }
    }

    public AudioDecoderOutputFormat OutputFormat => outputFormat;

    public bool IsEndOfStream => decoder.IsEndOfStream;

    public bool HasBufferedAudio
    {
        get
        {
            lock (stateLock)
            {
                ThrowIfDisposed();
                return bufferedLength > 0;
            }
        }
    }

    public void Start()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();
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

    public void Stop()
    {
        lock (stateLock)
        {
            if (disposed || stopped)
                return;

            stopped = true;
            bufferedOffset = 0;
            bufferedLength = 0;
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }
    }

    public bool PumpOnce()
    {
        ThrowIfDisposed();
        ThrowIfStopped();

        int bufferedBytes;
        lock (stateLock)
        {
            bufferedBytes = bufferedLength;
            if (bufferedBytes >= targetBufferedBytes)
                return true;
        }

        if (decoder.IsEndOfStream)
        {
            lock (stateLock)
                return bufferedLength > 0;
        }

        var bytesToRead = AlignToBlock(Math.Max(minReadBytes, targetBufferedBytes - bufferedBytes));
        var chunk = decoder.ReadBytes(bytesToRead);

        if (chunk.Length > 0)
            AppendChunk(chunk.Buffer, chunk.Offset, chunk.Length);

        lock (stateLock)
            return !chunk.IsEndOfStream || bufferedLength > 0;
    }

    public void PlayToEnd(CancellationToken cancellationToken = default)
    {
        Start();

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var hasMoreData = PumpOnce();
                if (!hasMoreData)
                    break;

                Thread.Sleep(DefaultPollMilliseconds);
            }
        }
        catch
        {
            Pause();
            throw;
        }
    }

    public Task PlayToEndAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ThrowIfStopped();
        return Task.Run(() => PlayToEnd(cancellationToken), cancellationToken);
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
            stopped = true;
            bufferedAudio = [];
            bufferedOffset = 0;
            bufferedLength = 0;
            silenceBuffer = [];
            SDL.SDL_PauseAudioDevice(deviceId, 1);
        }

        SDL.SDL_CloseAudioDevice(deviceId);
        decoder.Dispose();
        ReleaseSdlAudioSubsystem();
        GC.SuppressFinalize(this);
    }

    public static AudioDecoderOutputFormat GetPreferredFormat(
        int sampleRate = DefaultPreferredSampleRate,
        int channels = DefaultPreferredChannels,
        AVSampleFormat sampleFormat = AVSampleFormat.AV_SAMPLE_FMT_S16)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));

        if (channels <= 0)
            throw new ArgumentOutOfRangeException(nameof(channels));

        if (channels > byte.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(channels));

        var bytesPerSample = ffmpeg.av_get_bytes_per_sample(sampleFormat);
        if (bytesPerSample <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleFormat));

        _ = GetSdlAudioFormat(sampleFormat);
        return new AudioDecoderOutputFormat(sampleRate, channels, sampleFormat, bytesPerSample);
    }

    private static int CalculateBufferedBytes(AudioDecoderOutputFormat format, int milliseconds)
    {
        var bytes = (long)format.SampleRate * format.BlockAlign * milliseconds / 1000;
        return checked((int)Math.Max(format.BlockAlign, bytes));
    }

    private static ushort GetSdlAudioFormat(AVSampleFormat sampleFormat)
    {
        if (ffmpeg.av_sample_fmt_is_planar(sampleFormat) != 0)
            throw new NotSupportedException($"Planar audio format '{sampleFormat}' is not supported by SDL2-CS audio output.");

        return sampleFormat switch
        {
            AVSampleFormat.AV_SAMPLE_FMT_U8 => SDL.AUDIO_U8,
            AVSampleFormat.AV_SAMPLE_FMT_S16 => SDL.AUDIO_S16SYS,
            AVSampleFormat.AV_SAMPLE_FMT_S32 => SDL.AUDIO_S32SYS,
            AVSampleFormat.AV_SAMPLE_FMT_FLT => SDL.AUDIO_F32SYS,
            _ => throw new NotSupportedException($"Audio format '{sampleFormat}' is not supported by SDL2-CS audio output."),
        };
    }

    private int AlignToBlock(int value)
    {
        var remainder = value % outputFormat.BlockAlign;
        if (remainder == 0)
            return value;

        return checked(value + outputFormat.BlockAlign - remainder);
    }

    private void AppendChunk(byte[] source, int offset, int length)
    {
        if (length <= 0)
            return;

        lock (stateLock)
        {
            EnsureBufferCapacity(length);
            source.AsSpan(offset, length).CopyTo(bufferedAudio.AsSpan(bufferedOffset + bufferedLength, length));
            bufferedLength += length;
        }
    }

    private void EnsureBufferCapacity(int additionalBytes)
    {
        var requiredBytes = checked(bufferedLength + additionalBytes);
        var tailCapacity = bufferedAudio.Length - (bufferedOffset + bufferedLength);
        if (tailCapacity >= additionalBytes)
            return;

        if (requiredBytes <= bufferedAudio.Length)
        {
            if (bufferedLength > 0)
                Buffer.BlockCopy(bufferedAudio, bufferedOffset, bufferedAudio, 0, bufferedLength);

            bufferedOffset = 0;
            return;
        }

        var newCapacity = bufferedAudio.Length == 0
            ? Math.Max(requiredBytes, targetBufferedBytes)
            : Math.Max(requiredBytes, Math.Max(bufferedAudio.Length * 2, targetBufferedBytes));

        var newBuffer = new byte[newCapacity];
        if (bufferedLength > 0)
            Buffer.BlockCopy(bufferedAudio, bufferedOffset, newBuffer, 0, bufferedLength);

        bufferedAudio = newBuffer;
        bufferedOffset = 0;
    }

    private void EnsureSilenceCapacity(int requiredBytes)
    {
        if (requiredBytes <= silenceBuffer.Length)
            return;

        silenceBuffer = new byte[requiredBytes];
    }

    private void OnAudioCallback(IntPtr userdata, IntPtr stream, int len)
    {
        if (len <= 0)
            return;

        lock (stateLock)
        {
            if (disposed || stopped)
            {
                EnsureSilenceCapacity(len);
                Marshal.Copy(silenceBuffer, 0, stream, len);
                return;
            }

            var copiedBytes = 0;
            if (bufferedLength > 0)
            {
                copiedBytes = Math.Min(len, bufferedLength);
                Marshal.Copy(bufferedAudio, bufferedOffset, stream, copiedBytes);
                bufferedOffset += copiedBytes;
                bufferedLength -= copiedBytes;

                if (bufferedLength == 0)
                    bufferedOffset = 0;
            }

            var remainingBytes = len - copiedBytes;
            if (remainingBytes <= 0)
                return;

            EnsureSilenceCapacity(remainingBytes);
            Marshal.Copy(silenceBuffer, 0, IntPtr.Add(stream, copiedBytes), remainingBytes);
        }
    }

    private static InvalidOperationException CreateSdlException(string action)
    {
        var message = SDL.SDL_GetError();
        if (string.IsNullOrWhiteSpace(message))
            message = "Unknown SDL2 error.";

        return new InvalidOperationException($"Failed to {action}: {message}");
    }

    private static void RetainSdlAudioSubsystem()
    {
        lock (SdlAudioInitLock)
        {
            if (sdlAudioReferenceCount == 0)
            {
                var alreadyInitialized = (SDL.SDL_WasInit(SDL.SDL_INIT_AUDIO) & SDL.SDL_INIT_AUDIO) != 0;
                if (!alreadyInitialized)
                {
                    var result = SDL.SDL_InitSubSystem(SDL.SDL_INIT_AUDIO);
                    if (result != 0)
                        throw CreateSdlException("initialize SDL audio subsystem");

                    sdlAudioOwned = true;
                }
                else
                {
                    sdlAudioOwned = false;
                }
            }

            sdlAudioReferenceCount++;
        }
    }

    private static void ReleaseSdlAudioSubsystem()
    {
        lock (SdlAudioInitLock)
        {
            if (sdlAudioReferenceCount == 0)
                return;

            sdlAudioReferenceCount--;
            if (sdlAudioReferenceCount == 0 && sdlAudioOwned)
            {
                SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);
                sdlAudioOwned = false;
            }
        }
    }

    private void ThrowIfDisposed()
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(AudioOutput));
    }

    private void ThrowIfStopped()
    {
        if (stopped)
            throw new InvalidOperationException("Audio output has already been stopped.");
    }
}
