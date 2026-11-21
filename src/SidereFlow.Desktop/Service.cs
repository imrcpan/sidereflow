using System;
using System.Threading.Tasks;
using Avalonia.Threading;
using SidereFlow.Player;
using SidereFlow.Desktop.Localization;
using SidereFlow.Desktop.Presentation.Windows;
using SidereFlow.Desktop.Services;
using SidereFlow.Desktop.Settings;
using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;
using SidereFlow.MediaSource;

namespace SidereFlow.Desktop;

public class Service
{
    private static Lazy<Service> instance { get; } = new(() => new Service());
    public static Service Instance => instance.Value;

    private static readonly PerfItem perfBoot = PerfMeasurer.Get(
        "SidereFlow.Desktop.Service.Init");

    public static void Boot()
    {
        perfBoot.Start();
        var logger_instance = new Logger(onPanic: _ =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                Win.Panic.Open();
                Win.AllDisableOpen();
                Win.CloseAll(closePanic: false);
            });
        });
        logger_instance.Init();
        Logger.SetDefault(logger_instance);
        instance.Value.logger.Info("Service initialized.");
        perfBoot.End();
    }

    private readonly Logger logger;

    private Service()
    {
        logger = Logger.GetDefault();
        I18n = new I18nService();
        I18n.Init();
        var lang = I18n.AllLanguages();
        MediaLibrary = new MediaLibrary("./data/data.db");
        Gpu = new Gpu();
        _ = InitMediaManagerAsync();
        SettingStorage = new SettingStorage("./data/data.db");
        SettingTree = AppSettings.CreateTree(lang);
        SettingStorage.InitAsync().Wait();
        LoadLanguageConfigAsync().Wait();
        StateStore = new StateStore();
        PlayerCore = new PlayerCore();
        PlayerCore.Init();
        Event = new Event(StateStore, PlayerCore);
        Event.Init();
        BackgroundStore = new BackgroundStore(StateStore, Event);
        BackgroundStore.Init();
    }

    private async Task InitMediaManagerAsync()
    {
        await MediaLibrary.InitAsync();
#if DEBUG
        await MediaLibrary.AddDevConfigAsync();
#endif
    }

    private async Task LoadLanguageConfigAsync()
    {
        var config = await SettingStorage.LoadValueAsync(SettingKey.General_Basic_Language);
        var all = I18n.AllLanguages();
        if (all.Count == 0)
        {
            logger.Panic("No language resource found. App package is broken.", "");
            return;
        }
        var useLang = all[0].ShortCode;
        foreach (var item in all)
        {
            if (item.ShortCode == config)
                useLang = item.ShortCode;
        }
        I18n.SetLocalLanguage(useLang);
    }

    public StateStore StateStore { get; }
    public Event Event { get; }
    public Gpu Gpu { get; }
    public PlayerCore PlayerCore { get; }
    public MediaLibrary MediaLibrary { get; }
    public I18nService I18n { get; }
    public BackgroundStore BackgroundStore { get; }
    public SettingStorage SettingStorage { get; }
    public SettingPage[] SettingTree { get; }
}
