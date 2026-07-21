using Avalonia.Controls;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class PreferencesView : UserControl
{
    public PreferencesView()
    {
        InitializeComponent();
        DataContext = new PreferencesViewModel();
    }
}

public class PreferencesViewModel: ViewModelBase
{
    
}
