namespace SidereFlow.Desktop.Preferences;

public class PrefsPage(
    string title,
    PrefsGroup[] groups)
{
    public readonly string Title = title;
    public readonly PrefsGroup[] Groups = groups;
}
