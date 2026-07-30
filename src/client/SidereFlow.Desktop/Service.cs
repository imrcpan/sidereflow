using System.Threading.Tasks;
using SidereFlow.Core;
using SidereFlow.Desktop.Localization;
using SidereFlow.Desktop.Store;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop;

public class Service
{
    public static Service Instance { get; } = new();

    private Service()
    {
        Logger = new Logger();
        I18n = new I18nService(Logger);
        I18n.Init();
        var lang = I18n.AllLanguages();
        I18n.SetLocalLanguage(lang[0].ShortCode);
        StateStore = new StateStore(I18n);
        PlaylistStore = new PlaylistStore(Logger);
        Core = new SFCore(Logger);
        Core.Init();
        Event = new Event(StateStore, PlaylistStore, Core, Logger);
        Event.Init();
    }

    public Logger Logger { get; }
    public StateStore StateStore { get; }
    public PlaylistStore PlaylistStore { get; }
    public Event Event { get; }
    public SFCore Core { get; }
    public I18nService I18n { get; }
}
