using Avalonia.Controls;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Windows;

public partial class WinPreferences : Window
{
    public WinPreferences()
    {
        InitializeComponent();
        DataContext = new WinPreferencesViewModel();
    }
}

public class WinPreferencesViewModel: ViewModelBase
{
    
}
