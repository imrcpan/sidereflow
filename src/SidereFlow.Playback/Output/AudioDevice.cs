using SDL2;
using SidereFlow.Playback.Audio;

namespace SidereFlow.Playback.Output;

internal static class AudioDevice
{
    public static string?[] ScanDevices()
    {
        var deviceCount = SDL.SDL_GetNumAudioDevices(0);
        if (deviceCount < 0)
            throw AudioSdlUtils.CreateSdlException("get audio devices");

        var devices = new string?[deviceCount];

        for (var index = 0; index < deviceCount; index++)
        {
            var name = SDL.SDL_GetAudioDeviceName(index, 0);
            if (string.IsNullOrWhiteSpace(name))
            {
                devices[index] = null;
            }
            else
            {
                devices[index] = name;
            }
        }

        return devices;
    }
}
