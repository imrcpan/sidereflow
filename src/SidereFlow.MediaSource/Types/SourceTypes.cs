namespace SidereFlow.MediaSource.Types;

public enum SourceType
{
    Dir,
    Video,
    Audio,
    Subtitle,
    Lyrics,
    Other
}

public static class SourceTypeExtensions
{
    public static bool IsMedia(this SourceType type)
    {
        return type == SourceType.Audio || type == SourceType.Video;
    }

    public static bool IsVideo(this SourceType type)
    {
        return type == SourceType.Video;
    }
}

public record class SourceItem(
    SourceType Type,
    string RelativePath,
    string Filename,
    string Extension,
    long FileSize,
    string Title,
    string Author,
    string Album);

public class SourceTree(string relativePath)
{
    public string RelativePath { get; } = relativePath;
    public List<SourceTree> Dirs { get; } = [];
    public List<SourceItem> Files { get; } = [];

    public static SourceTree Empty { get; } = new(string.Empty);
}

public class SourceMeta(SourceItem[] items, SourceTree tree)
{
    public SourceItem[] Items { get; set; } = items;
    public SourceTree Tree { get; set; } = tree;
}
