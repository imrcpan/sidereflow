using Avalonia.Controls;

namespace SidereFlow.Desktop.Presentation.Base;

public partial class TemplateView : UserControl
{
    public TemplateView()
    {
        InitializeComponent();
        DataContext = new TemplateViewModel();
    }
}

public class TemplateViewModel : ViewModelBase
{
}
