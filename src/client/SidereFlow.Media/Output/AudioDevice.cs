using FFmpeg.AutoGen;
using SDL2;
using SidereFlow.Media.Audio;

namespace SidereFlow.Media.Output;

internal static class AudioDevice
{
    private const string DefaultDeviceDisplayName = "System Default";
    private const string UnknownDeviceDisplayName = "Unknown Output Device";

    // SDL2-CS 2.0.0 把 SDL_AUDIO_ALLOW_* 常量声明错了；
    // 这里使用 SDL2 头文件中的真实位掩码：1|2|4|8 = 15。
    private const int ProbeAllowedChanges = 0x0000000F;

    private static readonly SDL.SDL_AudioCallback ProbeCallback = OnProbeAudioCallback;

    public static AudioDeviceInfo[] ScanDevices()
    {
        using var lease = SdlAudioSubsystemLease.Acquire();

        var driverName = Normalize(SDL.SDL_GetCurrentAudioDriver());
        var devices = new List<AudioDeviceInfo>
        {
            ProbeDevice(
                deviceIndex: null,
                name: null,
                displayName: DefaultDeviceDisplayName,
                isSystemDefault: true,
                driverName: driverName),
        };

        var deviceCount = SDL.SDL_GetNumAudioDevices(0);
        if (deviceCount < 0)
            throw SdlAudioInterop.CreateSdlException("enumerate audio output devices");

        for (var index = 0; index < deviceCount; index++)
        {
            var deviceName = Normalize(SDL.SDL_GetAudioDeviceName(index, 0));
            devices.Add(ProbeDevice(
                deviceIndex: index,
                name: deviceName,
                displayName: string.IsNullOrWhiteSpace(deviceName) ? UnknownDeviceDisplayName : deviceName,
                isSystemDefault: false,
                driverName: driverName));
        }

        return [.. devices];
    }

    private static AudioDeviceInfo ProbeDevice(
        int? deviceIndex,
        string? name,
        string displayName,
        bool isSystemDefault,
        string? driverName)
    {
        var desiredSpec = new SDL.SDL_AudioSpec
        {
            freq = 48000,
            format = SdlAudioInterop.GetSdlAudioFormat(AVSampleFormat.AV_SAMPLE_FMT_S16),
            channels = 2,
            samples = 4096,
            callback = ProbeCallback,
            userdata = IntPtr.Zero,
        };

        uint deviceId = 0;

        try
        {
            deviceId = SDL.SDL_OpenAudioDevice(name!, 0, ref desiredSpec, out var obtainedSpec, ProbeAllowedChanges);
            if (deviceId == 0)
                throw SdlAudioInterop.CreateSdlException($"probe audio device '{displayName}'");

            var sampleFormat = SdlAudioInterop.GetAvSampleFormat(obtainedSpec.format);
            var outputFormat = new AudioDecoderOutputFormat(
                obtainedSpec.freq,
                obtainedSpec.channels,
                sampleFormat,
                SdlAudioInterop.GetBytesPerSample(sampleFormat));

            return new AudioDeviceInfo(
                deviceIndex,
                name,
                displayName,
                isSystemDefault,
                driverName,
                probeSucceeded: true,
                probeErrorMessage: null,
                outputFormat,
                obtainedSpec.samples,
                obtainedSpec.size);
        }
        catch (Exception ex)
        {
            return new AudioDeviceInfo(
                deviceIndex,
                name,
                displayName,
                isSystemDefault,
                driverName,
                probeSucceeded: false,
                probeErrorMessage: ex.Message,
                outputFormat: null,
                bufferFrames: 0,
                bufferBytes: 0);
        }
        finally
        {
            if (deviceId != 0)
                SDL.SDL_CloseAudioDevice(deviceId);
        }
    }

    private static string? Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static void OnProbeAudioCallback(IntPtr userdata, IntPtr stream, int len)
    {
    }
}
