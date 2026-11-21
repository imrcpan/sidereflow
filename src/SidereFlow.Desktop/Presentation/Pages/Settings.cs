using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SidereFlow.Desktop.Presentation.Base;
using SidereFlow.Desktop.Settings;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class SettingsView : UserControl
{
    private static readonly Logger logger = Logger.GetDefault();

    public SettingsView()
    {
        InitializeComponent();
        DataContext = new SettingsViewModel();
        SettingMenuInit();
    }

    private void SettingMenuInit()
    {
        var pages = Service.Instance.SettingTree;
        var panel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        foreach (var page in pages)
        {
            var itemGrid = CreateSettingMenuItem(page);
            panel.Children.Add(itemGrid);
        }
        SettingMenu.Content = panel;
    }

    private Border? activeMenuItem = null;

    private Grid CreateSettingMenuItem(SettingPage page)
    {
        var grid = new Grid();
        grid.Background = Brushes.Transparent;
        grid.HorizontalAlignment = HorizontalAlignment.Stretch;
        var border = new Border()
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(Color.Parse("#404040")),
        };
        var textBlock = new TextBlock
        {
            Margin = new Thickness(16, 4, 12, 4),
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.Parse("#ebebeb")),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            Text = Service.Instance.I18n.Get(page.I18nDisplayKey),
        };
        grid.Children.Add(border);
        grid.Children.Add(textBlock);
        grid.PointerPressed += (_, _) =>
        {
            activeMenuItem?.IsVisible = false;
            activeMenuItem = border;
            border.IsVisible = true;
            _ = SettingPageUpdate(page);
        };
        return grid;
    }

    private async Task SettingPageUpdate(SettingPage page)
    {
        SettingPage.Children.Clear();
        var panel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        foreach (var group in page.Groups)
        {
            var display = await CreateSettingGroup(page, group);
            panel.Children.Add(display);
        }
        SettingPage.Children.Add(panel);
    }

    private async Task<StackPanel> CreateSettingGroup(
        SettingPage page,
        SettingGroup group)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        panel.Children.Add(new TextBlock()
        {
            Margin = new Thickness(20, 20, 0, 0),
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.Parse("#ebebeb")),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            Text = Service.Instance.I18n.Get(group.I18nDisplayKey),
        });
        foreach (var config in group.Configs)
        {
            var display = await CreateSettingConfig(page, config);
            display.Height = 30;
            panel.Children.Add(display);
        }
        return panel;
    }

    private async Task<Grid> CreateSettingConfig(
        SettingPage page,
        SettingConfig config)
    {
        var display = config.Type switch
        {
            SettingConfigType.Bool => CreateConfigBool(page, config),
            SettingConfigType.Option => CreateConfigOption(page, config),
            _ => null,
        };
        if (display != null)
            return await display;
        logger.Fatal($"Setting Display Error: Unsupported config type <{config.Type}>.");
        return new Grid();
    }

    private Grid CreateConfigGridBase(SettingConfig config)
    {
        var grid = new Grid();
        grid.ColumnDefinitions = new ColumnDefinitions("Auto,*");
        grid.Margin = new Thickness(0, 16, 0, 0);
        grid.Children.Add(new TextBlock()
        {
            Margin = new Thickness(20, 0, 0, 0),
            Width = 120,
            FontSize = 15,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Text = Service.Instance.I18n.Get(config.I18nDisplayKey),
        });
        return grid;
    }

    private async Task<Grid> CreateConfigBool(
        SettingPage page,
        SettingConfig config)
    {
        var grid = CreateConfigGridBase(config);
        return grid;
    }

    private const int OptionMenuWidth = 120;

    private async Task<Grid> CreateConfigOption(
        SettingPage page,
        SettingConfig config)
    {
        var grid = CreateConfigGridBase(config);
        var valueLoad = await Service.Instance.SettingStorage
            .LoadValueAsync(config.Key);
        var valueDisplay = string.Empty;
        if (!string.IsNullOrWhiteSpace(valueLoad))
        {
            var option = config.ConfigOptions
                .FirstOrDefault(x => x.Key == valueLoad);
            if (option != null && !string.IsNullOrWhiteSpace(option.DisplayStrDirect))
                valueDisplay = option.DisplayStrDirect;
            else if (option != null && !string.IsNullOrWhiteSpace(option.I18nDisplayKey))
                valueDisplay = Service.Instance.I18n.Get(option.I18nDisplayKey);
        }
        var button = new Button()
        {
            FontSize = 14,
            Width = OptionMenuWidth,
            Padding = new Thickness(12, 6, 12, 6),
            CornerRadius = new CornerRadius(8),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Color.Parse("#2b2b2b")),
            Content = new Grid()
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children =
                {
                    new TextBlock()
                    {
                        Text = valueDisplay,
                    },
                    CreateSvgMenuDown(),
                }
            },
        };
        AddConfigOptionMenu(button, page, config);
        Grid.SetColumn(button, 1);
        grid.Children.Add(button);
        return grid;
    }

    private static Avalonia.Svg.Skia.Svg CreateSvgMenuDown()
    {
        const string path = "avares://sidereflow/Assets/Icons/menu_down.svg";
        var svg = new Avalonia.Svg.Skia.Svg(new Uri(path))
        {
            Width = 18,
            Height = 18,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Path = path,
        };
        Avalonia.Svg.Skia.Svg.SetCss(svg, "path { fill: #ebebeb;; }");
        return svg;
    }

    private void AddConfigOptionMenu(
        Button button,
        SettingPage page,
        SettingConfig config)
    {
        const string themeKey = "SelectListMenuFlyoutTheme";
        var theme = Application.Current!.Resources[themeKey];
        if (theme == null)
        {
            var ex = new NullReferenceException();
            var stackTrace = Environment.StackTrace;
            logger.Panic($"Theme {themeKey} is null.",
                $"{ex}{Environment.NewLine}Stack Trace:{Environment.NewLine}{stackTrace}");
        }
        var menu = new MenuFlyout();
        menu.FlyoutPresenterTheme = (ControlTheme)theme!;
        foreach (var option in config.ConfigOptions)
        {
            menu.Items.Add(CreateConfigOptionMenuItem(page, config, option));
        }
        button.Flyout = menu;
    }

    private MenuItem CreateConfigOptionMenuItem(
        SettingPage page,
        SettingConfig config,
        ConfigOption option)
    {
        const string themeKey = "SelectListMenuItemTheme";
        var theme = Application.Current!.Resources[themeKey];
        if (theme == null)
        {
            var ex = new NullReferenceException();
            var stackTrace = Environment.StackTrace;
            logger.Panic($"Theme {themeKey} is null.",
                $"{ex}{Environment.NewLine}Stack Trace:{Environment.NewLine}{stackTrace}");
        }
        var displayText = string.Empty;
        if (!string.IsNullOrWhiteSpace(option.DisplayStrDirect))
            displayText = option.DisplayStrDirect;
        else if (!string.IsNullOrWhiteSpace(option.I18nDisplayKey))
            displayText = Service.Instance.I18n.Get(option.I18nDisplayKey);
        return new MenuItem
        {
            FontSize = 14,
            Width = OptionMenuWidth,
            Theme = (ControlTheme)theme!,
            Command = new AsyncRelayCommand(async () =>
            {
                await Service.Instance.SettingStorage.SaveValueAsync(
                    config.Key, option.Key);
                await SettingPageUpdate(page);
            }),
            Header = new Border
            {
                Width = OptionMenuWidth,
                Height = 26,
                Background = Brushes.Transparent,
                Padding = new Thickness(12, 0, 12, 0),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        new TextBlock
                        {
                            Text = displayText,
                            HorizontalAlignment = HorizontalAlignment.Left,
                            VerticalAlignment = VerticalAlignment.Center,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            TextWrapping = TextWrapping.NoWrap,
                        }
                    }
                }
            }
        };
    }
}

public class SettingsViewModel : ViewModelBase
{
}
