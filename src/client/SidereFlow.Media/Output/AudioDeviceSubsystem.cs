using SDL2;

namespace SidereFlow.Media.Output;

public class AudioDeviceSubsystem : IDisposable
{
    private static bool init = false;

    public static void Init()
    {
        if (init)
            return;
        var alreadyInit = (SDL.SDL_WasInit(SDL.SDL_INIT_AUDIO) & SDL.SDL_INIT_AUDIO) != 0;
        if (alreadyInit)
        {
            init = true;
            return;
        }
        var hasError = SDL.SDL_InitSubSystem(SDL.SDL_INIT_AUDIO) != 0;
        if (hasError)
            throw AudioSdlUtils.CreateSdlException("initialize SDL audio subsystem");
        init = true;
    }

    public void Dispose()
    {
        SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);
        init = false;
        GC.SuppressFinalize(this);
    }
}
