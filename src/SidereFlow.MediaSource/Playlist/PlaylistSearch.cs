using System.Text;
using SidereFlow.Infra.Logging;
using SidereFlow.MediaSource.Types;
using TinyPinyin;

namespace SidereFlow.MediaSource.Playlist;

internal class SourceItemSearch(SourceItem item)
{
    public SourceItem SourceItem { get; } = item;
    public string SearchText { get; } = BuildSearchText(item);

    private static string BuildSearchText(SourceItem item)
    {
        var sb = new StringBuilder();
        AppendZh(item.Filename);
        AppendEn(item.Extension);
        AppendZh(item.Title);
        AppendZh(item.Author);
        AppendZh(item.Album);
        return sb.ToString().ToLowerInvariant();

        void AppendZh(string zh)
        {
            if (string.IsNullOrWhiteSpace(zh))
                return;
            sb.Append(zh);
            sb.Append(' ');
            var py = PinyinHelper.GetPinyin(zh);
            sb.Append(py);
            sb.Append(' ');
            sb.Append(py.Replace(" ", ""));
            sb.Append(' ');
            foreach (var p in py.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                sb.Append(p[0]);
            sb.Append(' ');
        }

        void AppendEn(string en)
        {
            if (string.IsNullOrWhiteSpace(en))
                return;
            sb.Append(en);
            sb.Append(' ');
        }
    }
}

public class PlaylistSearch
{
    private static readonly Logger logger = Logger.GetDefault();
    private SourceItemSearch[] searchIndex = [];

    public void Build(List<SourceItem> playlist)
    {
        if (playlist.Count == 0)
        {
            searchIndex = [];
            logger.Info($"PlaylistSearch: Clear search index.");
            return;
        }
        logger.Info($"PlaylistSearch: Build search for {playlist.Count} media.");
        var buildSearch = new SourceItemSearch[playlist.Count];
        for (var i = 0; i < playlist.Count; i++)
        {
            buildSearch[i] = new SourceItemSearch(playlist[i]);
        }
        searchIndex = buildSearch;
    }

    public IEnumerable<SourceItem> Search(string input)
    {
        input = input.Trim().ToLowerInvariant();
        if (input.Length == 0)
            return searchIndex.Select(x => x.SourceItem);
        IEnumerable<SourceItemSearch> items = searchIndex;
        var keywords = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var keyword in keywords)
        {
            items = items.Where(x => x.SearchText.Contains(keyword));
        }
        return items.Select(x => x.SourceItem);
    }
}
