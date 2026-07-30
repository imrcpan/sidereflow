using Avalonia.Controls;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        DataContext = new SettingsViewModel();
    }
}

public class SettingsViewModel: ViewModelBase
{
    
}
