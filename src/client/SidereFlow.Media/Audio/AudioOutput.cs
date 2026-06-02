using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace SidereFlow.Media.Audio;

internal sealed unsafe class AudioOutput : IDisposable
{
    private const int DefaultPreferredSampleRate = 48000;
    private const int DefaultPreferredChannels = 2;
    private const ushort DefaultDeviceBufferFrames = 4096;
    private const int DefaultTargetQueueMilliseconds = 120;
    private const int DefaultPollMilliseconds = 8;
    private const uint SdlInitAudio = 0x00000010;

    private static readonly object SdlAudioInitLock = new();
    private static int sdlAudioReferenceCount;
    private static bool sdlAudioOwned;

    private readonly object stateLock = new();
    private readonly AudioDecoder decoder;
    private readonly uint deviceId;
    private readonly AudioDecoderOutputFormat outputFormat;
    private readonly int minReadBytes;
    private readonly int targetQueuedBytes;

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

        uint createdDeviceId = 0;
        AudioDecoder? createdDecoder = null;

        try
        {
            var desiredSpec = new SdlAudioSpec
            {
                freq = preferredSampleRate,
                format = sdlSampleFormat,
                channels = (byte)preferredChannels,
                samples = deviceBufferFrames,
                callback = nint.Zero,
                userdata = nint.Zero,
            };

            createdDeviceId = SdlNative.OpenAudioDevice(deviceName, 0, ref desiredSpec, out var obtainedSpec, 0);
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
            targetQueuedBytes = AlignToBlock(Math.Max(minReadBytes, CalculateBufferedBytes(outputFormat, targetQueueMilliseconds)));
        }
        catch
        {
            createdDecoder?.Dispose();

            if (createdDeviceId != 0)
                SdlNative.CloseAudioDevice(createdDeviceId);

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
            ThrowIfDisposed();
            return SdlNative.GetQueuedAudioSize(deviceId) > 0;
        }
    }

    public void Start()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            ThrowIfStopped();
            SdlNative.PauseAudioDevice(deviceId, 0);
        }
    }

    public void Pause()
    {
        lock (stateLock)
        {
            ThrowIfDisposed();
            SdlNative.PauseAudioDevice(deviceId, 1);
        }
    }

    public void Stop()
    {
        lock (stateLock)
        {
            if (disposed || stopped)
                return;

            stopped = true;
            SdlNative.PauseAudioDevice(deviceId, 1);
            SdlNative.ClearQueuedAudio(deviceId);
        }
    }

    public bool PumpOnce()
    {
        ThrowIfDisposed();
        ThrowIfStopped();

        var queuedBytes = checked((int)SdlNative.GetQueuedAudioSize(deviceId));
        if (queuedBytes >= targetQueuedBytes)
            return true;

        if (decoder.IsEndOfStream)
            return queuedBytes > 0;

        var bytesToRead = AlignToBlock(Math.Max(minReadBytes, targetQueuedBytes - queuedBytes));
        var chunk = decoder.ReadBytes(bytesToRead);

        if (chunk.Length > 0)
            QueueChunk(chunk);

        return !chunk.IsEndOfStream || SdlNative.GetQueuedAudioSize(deviceId) > 0;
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

        disposed = true;
        stopped = true;

        SdlNative.PauseAudioDevice(deviceId, 1);
        SdlNative.ClearQueuedAudio(deviceId);
        SdlNative.CloseAudioDevice(deviceId);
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
            throw new NotSupportedException($"Planar audio format '{sampleFormat}' is not supported by SDL queued audio.");

        return sampleFormat switch
        {
            AVSampleFormat.AV_SAMPLE_FMT_U8 => SdlNative.AudioU8,
            AVSampleFormat.AV_SAMPLE_FMT_S16 => SdlNative.AudioS16Sys,
            AVSampleFormat.AV_SAMPLE_FMT_S32 => SdlNative.AudioS32Sys,
            AVSampleFormat.AV_SAMPLE_FMT_FLT => SdlNative.AudioF32Sys,
            _ => throw new NotSupportedException($"Audio format '{sampleFormat}' is not supported by SDL audio output."),
        };
    }

    private int AlignToBlock(int value)
    {
        var remainder = value % outputFormat.BlockAlign;
        if (remainder == 0)
            return value;

        return checked(value + outputFormat.BlockAlign - remainder);
    }

    private void QueueChunk(AudioDecoderChunk chunk)
    {
        if (chunk.Length <= 0)
            return;

        fixed (byte* bufferPointer = &chunk.Buffer[chunk.Offset])
        {
            var result = SdlNative.QueueAudio(deviceId, (nint)bufferPointer, checked((uint)chunk.Length));
            if (result != 0)
                throw CreateSdlException("queue audio samples");
        }
    }

    private static InvalidOperationException CreateSdlException(string action)
    {
        var errorPointer = SdlNative.GetError();
        var message = errorPointer == nint.Zero
            ? "Unknown SDL2 error."
            : Marshal.PtrToStringUTF8(errorPointer) ?? "Unknown SDL2 error.";
        return new InvalidOperationException($"Failed to {action}: {message}");
    }

    private static void RetainSdlAudioSubsystem()
    {
        lock (SdlAudioInitLock)
        {
            if (sdlAudioReferenceCount == 0)
            {
                var alreadyInitialized = (SdlNative.WasInit(SdlInitAudio) & SdlInitAudio) != 0;
                if (!alreadyInitialized)
                {
                    var result = SdlNative.InitSubSystem(SdlInitAudio);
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
                SdlNative.QuitSubSystem(SdlInitAudio);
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

    [StructLayout(LayoutKind.Sequential)]
    private struct SdlAudioSpec
    {
        public int freq;
        public ushort format;
        public byte channels;
        public byte silence;
        public ushort samples;
        public ushort padding;
        public uint size;
        public nint callback;
        public nint userdata;
    }

    private static class SdlNative
    {
        private const string LibraryName = "SDL2";

        public const ushort AudioU8 = 0x0008;
        public static readonly ushort AudioS16Sys = BitConverter.IsLittleEndian ? (ushort)0x8010 : (ushort)0x9010;
        public static readonly ushort AudioS32Sys = BitConverter.IsLittleEndian ? (ushort)0x8020 : (ushort)0x9020;
        public static readonly ushort AudioF32Sys = BitConverter.IsLittleEndian ? (ushort)0x8120 : (ushort)0x9120;

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_InitSubSystem")]
        public static extern int InitSubSystem(uint flags);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_QuitSubSystem")]
        public static extern void QuitSubSystem(uint flags);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_WasInit")]
        public static extern uint WasInit(uint flags);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetError")]
        public static extern nint GetError();

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_OpenAudioDevice")]
        public static extern uint OpenAudioDevice(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string? device,
            int iscapture,
            ref SdlAudioSpec desired,
            out SdlAudioSpec obtained,
            int allowedChanges);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_CloseAudioDevice")]
        public static extern void CloseAudioDevice(uint dev);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_PauseAudioDevice")]
        public static extern void PauseAudioDevice(uint dev, int pauseOn);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_ClearQueuedAudio")]
        public static extern void ClearQueuedAudio(uint dev);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetQueuedAudioSize")]
        public static extern uint GetQueuedAudioSize(uint dev);

        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_QueueAudio")]
        public static extern int QueueAudio(uint dev, nint data, uint length);
    }
}
