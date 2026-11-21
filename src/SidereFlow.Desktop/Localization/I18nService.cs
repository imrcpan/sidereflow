using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Localization;

public class I18nService
{
    private static readonly Logger logger = Logger.GetDefault();
    private readonly Dictionary<string, Dictionary<string, string>> langAll = [];

    private Dictionary<string, string>? langLocal;

    public void Init()
    {
        Scan();
    }

    private void Scan()
    {
        var group1 = ReadDir("./lang");
        var group2 = ReadDir("./language");
        foreach (var file in group1.Concat(group2))
        {
            try
            {
                logger.Info($"I18n: Checking <{file}>.");
                var extension = Path.GetExtension(file);
                if (extension != ".txt" && extension != ".lang")
                    continue;
                if (!I18nLoader.TryLoadFile(file, out var lang))
                    continue;
                if (!lang.TryGetValue(I18n.Lang_ShortCode, out var langShortCode))
                    continue;
                if (string.IsNullOrWhiteSpace(langShortCode))
                    continue;
                if (!lang.TryGetValue(I18n.Lang_ShortCode, out var langLocalName))
                    continue;
                if (string.IsNullOrWhiteSpace(langLocalName))
                    continue;
                langAll[langShortCode] = lang;
                logger.Info($"I18n: Language resource <{langShortCode}> loaded.");
            }
            catch (Exception ex)
            {
                logger.Error($"I18n cannot load file <{file}>: {ex.Message}");
            }
        }
        logger.Info($"I18n: Loaded {langAll.Count} languages.");
    }

    private string[] ReadDir(string dirpath)
    {
        try
        {
            if (!Directory.Exists(dirpath))
                return [];
            return Directory.GetFiles(dirpath);
        }
        catch (Exception ex)
        {
            logger.Error($"I18n cannot read dir <{dirpath}>: {ex.Message}");
        }
        return [];
    }

    public List<(string ShortCode, string LocalName)> AllLanguages()
    {
        var result = new List<(string ShortCode, string LocalName)>();
        foreach (var lang in langAll.Values)
        {
            if (!lang.TryGetValue(I18n.Lang_ShortCode, out var langShortCode))
                continue;
            if (string.IsNullOrWhiteSpace(langShortCode))
                continue;
            if (!lang.TryGetValue(I18n.Lang_LocalName, out var langLocalName))
                continue;
            if (string.IsNullOrWhiteSpace(langLocalName))
                continue;
            if (langShortCode == "en")
                result.Insert(0, (langShortCode, langLocalName));
            else
                result.Add((langShortCode, langLocalName));
        }
        return result;
    }

    public void SetLocalLanguage(string langShortCode)
    {
        if (!langAll.TryGetValue(langShortCode, out var lang))
            throw new ArgumentException($"Language resource <{langShortCode}> not found.");
        langLocal = lang;
    }

    public string Get(string key)
    {
        var value = FindKey(key);
        if (!string.IsNullOrWhiteSpace(value))
            return value;
        logger.Error($"Language resource of key <{key}> not found.");
        return "???";
    }

    private string FindKey(string key)
    {
        if (langLocal == null)
        {
            logger.Fatal("Local language not set.");
            return string.Empty;
        }
        if (!langLocal.TryGetValue(key, out var value))
            return string.Empty;
        return value;
    }
}
