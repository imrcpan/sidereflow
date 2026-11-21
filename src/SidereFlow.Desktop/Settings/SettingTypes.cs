using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SidereFlow.Desktop.Settings;

[JsonSerializable(typeof(SettingValue))]
[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Default,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
public partial class SettingJsonContext : JsonSerializerContext
{
}

public class SettingValue
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

public class SettingPage
{
    public required string I18nDisplayKey { get; init; }
    public required SettingGroup[] Groups { get; init; }
}

public class SettingGroup
{
    public required string I18nDisplayKey { get; init; }
    public required SettingConfig[] Configs { get; init; }
}

public enum SettingConfigType
{
    Bool,
    Option,
}

public class SettingConfig
{
    public required string Key { get; init; }
    public required string I18nDisplayKey { get; init; }
    public required SettingConfigType Type { get; init; }
    public string DefaultValue { get; init; } = string.Empty;
    public ConfigOption[] ConfigOptions { get; init; } = [];
}

public class ConfigOption
{
    public required string Key { get; init; }
    public string? I18nDisplayKey { get; init; }
    public string? DisplayStrDirect { get; init; }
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
