using System;
using System.Collections.Generic;
using System.IO;
using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Playlist;

public class PlaylistFsScanner(Logger logger)
{
    public void Scan(string path, out SourceItem[] items, out SourceTree tree)
    {
        var pathRoot = Path.GetFullPath(path);
        logger.Debug(() => $"Playlist Start Scanning Path: {pathRoot}");
        var pathScan = Path.GetFullPath(path);
        var itemList = new List<SourceItem>();
        ScanDir(pathRoot, pathScan, in itemList, out var subTree);
        items = itemList.ToArray();
        tree = new SourceTree(
            fullPath: pathScan,
            dirs: subTree.Dirs,
            files: subTree.Files);
    }

    private void ScanDir(string pathRoot, string pathScan, in List<SourceItem> items, out SourceSubTree subTree)
    {
        subTree = new SourceSubTree(
            relativePath: Path.GetRelativePath(pathRoot, pathScan),
            dirname: Path.GetFileName(pathScan));

        foreach (var pathFile in Directory.GetFiles(pathRoot))
        {
            logger.Debug(() => $"Playlist Scan File: {pathFile}");
            var item = CreateSourceItem(pathRoot, pathFile);
            items.Add(item);
            subTree.Files.Add(item);
        }

        foreach (var pathDir in Directory.GetDirectories(pathRoot))
        {
            logger.Debug(() => $"Playlist Scan Dir: {pathDir}");
            var item = CreateSourceItem(pathRoot, pathDir);
            items.Add(item);
            ScanDir(pathRoot, pathDir, in items, out var subTreeInter);
            subTree.Dirs.Add(subTreeInter);
        }
    }

    private SourceItem CreateSourceItem(string pathRoot, string pathSource)
    {
        if (Directory.Exists(pathSource))
        {
            return new SourceItem(
                type: SourceType.Dir,
                relativePath: Path.GetRelativePath(pathRoot, pathSource),
                filename: Path.GetFileName(pathSource),
                extension: string.Empty,
                fileSize: -1,
                title: string.Empty,
                author: string.Empty,
                album: string.Empty);
        }
        if (!File.Exists(pathSource))
        {
            var error = $"CreateSourceItem Failed: Target filepath <{pathSource}> does not exist.";
            logger.Fatal(error);
            throw new FileNotFoundException(error);
        }
        var relativePath = Path.GetRelativePath(pathRoot, pathSource);
        var filename = Path.GetFileNameWithoutExtension(pathSource);
        var extension = Path.GetExtension(pathSource).TrimStart('.').ToLower();
        var fileSize = new FileInfo(pathSource).Length;
        if (extension is "mp4" or "mkv" or "avi" or "mov" or "wmv" or "webm")
        {
            return new SourceItem(
                type: SourceType.Video,
                relativePath: relativePath,
                filename: filename,
                extension: extension,
                fileSize: fileSize,
                title: string.Empty,
                author: string.Empty,
                album: string.Empty);
        }
        if (extension is "flac" or "mp3" or "ogg" or "aac" or "wav" or "m4a" or "wma")
        {
            var title = string.Empty;
            var author = string.Empty;
            var album = string.Empty;
            try
            {
                var file = TagLib.File.Create(pathSource);
                title = file.Tag.Title ?? string.Empty;
                author = file.Tag.FirstPerformer ?? string.Empty;
                album = file.Tag.Album ?? string.Empty;
            }
            catch (Exception ex)
            {
                var error = $"Error when parsing metadata of file <{pathSource}>: {ex.Message}";
                logger.Error(error);
            }
            return new SourceItem(
                type: SourceType.Audio,
                relativePath: relativePath,
                filename: filename,
                extension: extension,
                fileSize: fileSize,
                title: title,
                author: author,
                album: album);
        }
        if (extension is "lrc")
        {
            return new SourceItem(
                type: SourceType.Lyrics,
                relativePath: relativePath,
                filename: filename,
                extension: extension,
                fileSize: fileSize,
                title: string.Empty,
                author: string.Empty,
                album: string.Empty);
        }
        if (extension is "srt")
        {
            return new SourceItem(
                type: SourceType.Subtitle,
                relativePath: relativePath,
                filename: filename,
                extension: extension,
                fileSize: fileSize,
                title: string.Empty,
                author: string.Empty,
                album: string.Empty);
        }
        return new SourceItem(
            type: SourceType.Other,
            relativePath: relativePath,
            filename: filename,
            extension: extension,
            fileSize: fileSize,
            title: string.Empty,
            author: string.Empty,
            album: string.Empty);
    }
}
