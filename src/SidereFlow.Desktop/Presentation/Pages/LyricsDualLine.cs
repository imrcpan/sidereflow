using Avalonia.Controls;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class LyricsDualLineView : UserControl
{
    public LyricsDualLineView()
    {
        InitializeComponent();
        DataContext = new LyricsDualLineViewModel();
    }
}

public class LyricsDualLineViewModel : ViewModelBase
{

}