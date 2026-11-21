using Avalonia.Controls;
using SidereFlow.Desktop.Presentation.Base;

namespace SidereFlow.Desktop.Presentation.Pages;

public partial class LyricsView : UserControl
{
    public LyricsView()
    {
        InitializeComponent();
        DataContext = new LyricsViewModel();
    }
}

public class LyricsViewModel : ViewModelBase
{

}
