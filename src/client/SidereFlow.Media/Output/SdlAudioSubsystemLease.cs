using SDL2;

namespace SidereFlow.Media.Output;

internal sealed class SdlAudioSubsystemLease : IDisposable
{
    private static readonly Lock InitLock = new();
    private static int refCount;
    private static bool owned;

    private bool released;

    private SdlAudioSubsystemLease()
    {
    }

    public static SdlAudioSubsystemLease Acquire()
    {
        lock (InitLock)
        {
            if (refCount == 0)
            {
                var alreadyInitialized = (SDL.SDL_WasInit(SDL.SDL_INIT_AUDIO) & SDL.SDL_INIT_AUDIO) != 0;
                if (!alreadyInitialized)
                {
                    var result = SDL.SDL_InitSubSystem(SDL.SDL_INIT_AUDIO);
                    if (result != 0)
                        throw SdlAudioInterop.CreateSdlException("initialize SDL audio subsystem");

                    owned = true;
                }
                else
                {
                    owned = false;
                }
            }

            refCount++;
            return new SdlAudioSubsystemLease();
        }
    }

    public void Dispose()
    {
        lock (InitLock)
        {
            if (released)
                return;

            released = true;
            if (refCount == 0)
                return;

            refCount--;
            if (refCount == 0 && owned)
            {
                SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);
                owned = false;
            }
        }
    }
}
