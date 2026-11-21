using System.Collections.Generic;
using System.IO;

namespace SidereFlow.Desktop.Localization;

public class I18nLoader
{
    public static bool TryLoadFile(string filepath, out Dictionary<string, string> lang)
    {
        var dict = new Dictionary<string, string>();
        var lines = File.ReadAllLines(filepath);
        if (lines.Length < 2)
        {
            lang = [];
            return false;
        }
        var maxIndex = lines.Length - 2;
        for (var i = 0; i <= maxIndex; i++)
        {
            var key = lines[i].Trim();
            var value = lines[i + 1].Trim();
            if (string.IsNullOrWhiteSpace(key) || key.StartsWith('#'))
                continue;
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith('#'))
                continue;
            dict[key] = value;
        }
        lang = dict;
        return dict.Count > 0;
    }
}
