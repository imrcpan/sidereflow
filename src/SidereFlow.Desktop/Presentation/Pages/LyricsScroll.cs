using Avalonia.Controls;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class LyricsScrollView : UserControl
{
    public LyricsScrollView()
    {
        InitializeComponent();
        DataContext = new LyricsScrollViewModel();
    }
}

public class LyricsScrollViewModel : ViewModelBase
{

}