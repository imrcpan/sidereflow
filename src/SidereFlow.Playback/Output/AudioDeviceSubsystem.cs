using SDL2;

namespace SidereFlow.Playback.Output;

internal static class AudioDeviceSubsystem
{
    private static bool init = false;

    public static bool HasInit => init;
    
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

    public static void Quit()
    {
        SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);
        init = false;
    }
}
