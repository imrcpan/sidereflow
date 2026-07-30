namespace SidereFlow.Desktop.Settings;

public class SettingPage(
    string key,
    string i18nTitle,
    SettingGroup[] groups)
{
    public readonly string I18nTitle = i18nTitle;
    public readonly SettingGroup[] Groups = groups;
}
