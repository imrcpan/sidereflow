using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Localization;
using TagLib.NonContainer;

namespace SidereFlow.Desktop.Settings;

public partial class SettingModel(I18nService i18nService) : ObservableObject
{
    private static SettingPage Page(
        string key,
        string pageI18nTitle,
        params SettingGroup[] groups)
        => new(key, pageI18nTitle, groups);

    private static SettingGroup Group(
        string key,
        string groupI18nTitle,
        params SettingItem[] items)
        => new(key, groupI18nTitle, items);

    private static SettingItem Item(
        string key,
        string i18nName,
        SettingDataType type,
        string defaultValue,
        OptionItem[]? options = null)
        => new(key, i18nName, type, defaultValue, options);

    private static OptionItem Option(
        string key,
        string? displayDirect = null,
        string? displayI18n = null)
        => new(key, displayDirect, displayI18n);

    [ObservableProperty] private SettingPage[] tree =
    [
        Page(
            key: "general",
            pageI18nTitle: I18n.Settings_General,
            Group(
                key: "basic",
                groupI18nTitle: I18n.Settings_General_Basic,
                Item(
                    key: "language",
                    i18nName: I18n.Settings_General_Basic_Language,
                    type: SettingDataType.Option,
                    defaultValue: "en",
                    options: i18nService.AllLanguages()
                        .Select(x => Option(x.ShortCode, x.LocalName))
                        .ToArray()
                ),
                Item(
                    key: "player_style",
                    i18nName: I18n.Settings_General_Basic_PlayerStyle,
                    type: SettingDataType.Option,
                    defaultValue: "dark",
                    options:
                    [
                        Option(key: "simple", displayI18n: I18n.Settings_General_Basic_PlayerStyle_Simple),
                        Option(key: "colorful", displayI18n: I18n.Settings_General_Basic_PlayerStyle_Colorful),
                    ]
                )
            )
        )
    ];
}
