using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.Desktop.Localization;
using TagLib.NonContainer;

namespace SidereFlow.Desktop.Settings;

public static class SettingKey
{
    public const string General_Basic_Language =
        nameof(General_Basic_Language);
}

public static class AppSettings
{
    public static SettingPage[] CreateTree(
        List<(string ShortCode, string LocalName)> languages) =>
    [
        new SettingPage()
        {
            I18nDisplayKey = I18n.Settings_General,
            Groups =
            [
                new SettingGroup()
                {
                    I18nDisplayKey = I18n.Settings_General_Basic,
                    Configs =
                    [
                        new SettingConfig()
                        {
                            Key = SettingKey.General_Basic_Language,
                            I18nDisplayKey = I18n.Settings_General_Basic_Language,
                            Type = SettingConfigType.Option,
                            ConfigOptions = languages
                                .Select(x => new ConfigOption()
                                {
                                    Key = x.ShortCode,
                                    DisplayStrDirect = x.LocalName
                                }).ToArray(),
                        }
                    ],
                }
            ],
        },
    ];
}
