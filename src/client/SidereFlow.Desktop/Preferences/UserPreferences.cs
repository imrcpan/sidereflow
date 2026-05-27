using SidereFlow.Desktop.Localization;

namespace SidereFlow.Desktop.Preferences;

public class UserPreferences
{
    public readonly PrefsPage[] Pages =
    [
        new PrefsPage(
            title: I18n.Prefs_General,
            groups:
            [
                new PrefsGroup(
                    title: I18n.Prefs_General_Basic,
                    items:
                    [
                        new PrefsItem(
                            name: I18n.Prefs_General_Basic_Language,
                            type: PrefsType.Option,
                            defaultValue: "en",
                            options:
                            [
                                new POption("en", "English"),
                                new POption("cn", "中文"),
                            ]
                        ),
                        new PrefsItem(
                            name: I18n.Prefs_General_Basic_Theme,
                            type: PrefsType.I18nOption,
                            defaultValue: "dark",
                            options:
                            [
                                new POption("dark", I18n.Prefs_General_Basic_Theme_Dark),
                                new POption("light", I18n.Prefs_General_Basic_Theme_Light),
                            ]
                        ),
                    ]
                ),
                new PrefsGroup(
                    title: I18n.Prefs_General_AdvanceTheme,
                    items:
                    [
                        new PrefsItem(
                            name: I18n.Prefs_General_AdvanceTheme_EnableAdvanceTheme,
                            type: PrefsType.Bool,
                            defaultValue: "false"
                        ),
                    ]
                ),
            ]
        ),
        new PrefsPage(
            title: I18n.Prefs_Advance,
            groups:
            [
                new PrefsGroup(
                    title: I18n.Prefs_Advance_Debug,
                    items:
                    [
                        new PrefsItem(
                            name: I18n.Prefs_Advance_Debug_ShowSystemTitleBar,
                            type: PrefsType.Bool,
                            defaultValue: "false"
                        ),
                    ]
                ),
            ]
        ),
    ];
}
