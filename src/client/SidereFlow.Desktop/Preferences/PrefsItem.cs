namespace SidereFlow.Desktop.Preferences;

public enum PrefsType
{
    Bool,
    Option,
    I18nOption,
}

public readonly struct POption(string key, string display)
{
    public readonly string Key = key;
    public readonly string Display = display;
}

public class PrefsItem(
    string name,
    PrefsType type,
    string defaultValue,
    POption[]? options = null,
    POption[]? i18nOptions = null)
{
}
