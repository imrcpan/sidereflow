using System.Collections.Generic;

namespace SidereFlow.Desktop.Playlist;

public enum SourceType
{
    Dir,
    Video,
    Audio,
    Subtitle,
    Lyrics,
    Other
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
    public readonly SourceType Type = type;
    public readonly string RelativePath = relativePath;
    public readonly string Filename = filename;
    public readonly string Extension = extension;
    public readonly long FileSize = fileSize;
    public readonly string Title = title;
    public readonly string Author = author;
    public readonly string Album = album;
}

public class SourceTree(string fullPath, List<SourceSubTree> dirs, List<SourceItem> files)
{
    public readonly string FullPath = fullPath;
    public readonly List<SourceSubTree> Dirs = dirs;
    public readonly List<SourceItem> Files = files;
}

public class SourceSubTree(string relativePath, string dirname)
{
    public readonly string RelativePath = relativePath;
    public readonly string Dirname = dirname;
    public readonly List<SourceSubTree> Dirs = [];
    public readonly List<SourceItem> Files = [];
}
