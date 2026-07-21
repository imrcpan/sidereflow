using System.Threading.Tasks;
using SidereFlow.Core;
using SidereFlow.Desktop.Store;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop;

public class Service
{
    public static Service Instance { get; } = new();

    private Service()
    {
        Logger = new Logger();
        StateStore = new StateStore();
        PlaylistStore = new PlaylistStore(Logger);
        Core = new SFCore(Logger);
        Event = new Event(StateStore, PlaylistStore, Core, Logger);
        Core.Init();
        Task.Run(Event.ListenPlayProgress);
        Task.Run(Event.ScanChosenPlaylist);
    }

    public Logger Logger { get; }
    public StateStore StateStore { get; }
    public PlaylistStore PlaylistStore { get; }
    public Event Event { get; }
    public SFCore Core { get; }
}
