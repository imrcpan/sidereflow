using System.Text.Json.Serialization;

namespace SidereFlow.Core.Playlist;

[JsonSerializable(typeof(SourceType))]
[JsonSerializable(typeof(SourceItem))]
[JsonSerializable(typeof(SourceItem[]))]
[JsonSerializable(typeof(List<SourceItem>))]
[JsonSerializable(typeof(SourceSubTree))]
[JsonSerializable(typeof(SourceSubTree[]))]
[JsonSerializable(typeof(List<SourceSubTree>))]
[JsonSerializable(typeof(SourceTree))]
[JsonSerializable(typeof(SourceTree[]))]
[JsonSerializable(typeof(List<SourceTree>))]
[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Default,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
public partial class SourceTypesContext : JsonSerializerContext
{
}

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

public class SourceItem(
    SourceType type,
    string relativePath,
    string filename,
    string extension,
    long fileSize,
    string title,
    string author,
    string album)
{
    public SourceType Type { get; } = type;
    public string RelativePath { get; } = relativePath;
    public string Filename { get; } = filename;
    public string Extension { get; } = extension;
    public long FileSize { get; } = fileSize;
    public string Title { get; } = title;
    public string Author { get; } = author;
    public string Album { get; } = album;
}

public class SourceTree(string fullPath, List<SourceSubTree> dirs, List<SourceItem> files)
{
    public string FullPath { get; } = fullPath;
    public List<SourceSubTree> Dirs { get; } = dirs;
    public List<SourceItem> Files { get; } = files;

    public static SourceTree Empty => new(string.Empty, [], []);
}

public class SourceSubTree(string relativePath, string dirname)
{
    public string RelativePath { get; } = relativePath;
    public string Dirname { get; } = dirname;
    public List<SourceSubTree> Dirs { get; } = [];
    public List<SourceItem> Files { get; } = [];
}

public class SourceMeta(SourceItem[] items, SourceTree tree)
{
    public SourceItem[] Items { get; set; } = items;
    public SourceTree Tree { get; set; } = tree;
}
