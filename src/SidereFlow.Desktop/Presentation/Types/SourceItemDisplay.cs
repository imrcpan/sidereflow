using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using SidereFlow.MediaSource.Playlist;
using SidereFlow.MediaSource.Types;

namespace SidereFlow.Desktop.Presentation.Types;

public class SourceItemDisplayGroup(IReadOnlyList<SourceItem> items)
{
    public SourceItem this[int index] => items[index];
    public int Count => items.Count;

    public SourceItemDisplay[] MediaItems { get; } = items
        .Where(x => x.Type.IsMedia())
        .Select(x => new SourceItemDisplay(x))
        .ToArray();

    public IReadOnlyList<SourceItem> Value => items;

    public static SourceItemDisplayGroup Empty { get; } = new([]);
}

public partial class SourceItemDisplay(SourceItem item) : ObservableObject
{
    public SourceItem SourceItem => item;

    public string ExtensionUpper => item.Extension.ToUpper();
    public bool IsMedia => item.Type.IsMedia();
    public bool IsVideo => item.Type.IsVideo();

    [ObservableProperty] private bool active = false;
}
