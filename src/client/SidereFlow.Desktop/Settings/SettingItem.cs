using System;

namespace SidereFlow.Desktop.Settings;

public enum SettingDataType
{
    Bool,
    Option,
}

public class OptionItem
{
    public OptionItem(string key, string? displayDirect, string? displayI18n)
    {
        Key = key;
        DisplayDirect = string.IsNullOrWhiteSpace(displayDirect) ? null : displayDirect;
        DisplayI18n = string.IsNullOrWhiteSpace(displayI18n) ? null : displayI18n;
        if (DisplayDirect == null && DisplayI18n == null)
            throw new ArgumentException("OptionItem of settings does not have valid display string.");
        if (DisplayDirect != null && DisplayI18n != null)
            throw new ArgumentException("OptionItem of settings cannot have multiple display string.");
    }

    public readonly string Key;
    public readonly string? DisplayDirect;
    public readonly string? DisplayI18n;
}

public class SettingItem(
    string key,
    string i18nName,
    SettingDataType type,
    string defaultValue,
    OptionItem[]? options = null)
{
}
