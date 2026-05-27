using System;
using System.Collections.Generic;
using System.IO;
using SidereFlow.Desktop.Store;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Localization;

public class I18nService
{
    private readonly Logger logger;
    private readonly ErrorStore errorStore;
    private readonly string lang;

    private readonly Dictionary<string, string> en;
    private readonly Dictionary<string, string> local;

    public I18nService(string dir, string lang, Logger logger, ErrorStore errorStore)
    {
        this.logger = logger;
        this.errorStore = errorStore;
        this.lang = lang;
        LoadFromFile(Path.Combine(dir, "en.json"), out en);
        LoadFromFile(Path.Combine(dir, $"{lang}.json"), out local);
    }

    public string? GetValue(string key)
    {
        if (local.TryGetValue(key, out var valueLocal))
            return valueLocal;
        logger.Debug(() => $"Failed loading key <{key}> for i18n language <{lang}>. Fallback to en.");
        if (en.TryGetValue(key, out var valueEn))
            return valueEn;
        logger.Fatal($"Failed loading key <{key}> for fallback language en.");
        return null;
    }

    private bool LoadFromFile(string? filepath, out Dictionary<string, string> i18n)
    {
        i18n = new Dictionary<string, string>();
        if (filepath == null)
            return false;
        if (string.IsNullOrWhiteSpace(filepath))
            return false;
        if (!File.Exists(filepath))
        {
            var msg = $"Cannot find i18n soure file at <{filepath}>.";
            logger.Fatal(msg);
            return false;
        }
        try
        {
            i18n = I18nLoader.LoadFromFile(filepath);
            return true;
        }
        catch (Exception ex)
        {
            var msg = $"Error when loading i18n file at <{filepath}>: {ex.Message}";
            logger.Fatal(msg);
            return false;
        }
    }
}
