using SidereFlow.Infra.Logging;

namespace SidereFlow.Core.Playlist;

internal class PlaylistFsScanner(Logger logger)
{
    public void Scan(string path, int maxThread, out SourceItem[] items, out SourceTree tree)
    {
        var pathRoot = Path.GetFullPath(path);
        logger.Debug(() => $"Playlist Start Scanning Path: {pathRoot}");
        var itemList = new List<SourceItem>();
        var scanCompleteCts = new CancellationTokenSource();
        var monitorTimeStart = DateTimeOffset.UtcNow;
        var monitorThread = Task.Run(() =>
        {
            while (true)
            {
                Thread.Sleep(500);
                var usage = GetTimeUsageString(DateTimeOffset.UtcNow - monitorTimeStart);
                logger.Info($"PlaylistFsScanner: Find {itemList.Count} items after {usage}.");

                if (!scanCompleteCts.IsCancellationRequested)
                    continue;

                var total = GetTimeUsageString(DateTimeOffset.UtcNow - monitorTimeStart);
                logger.Info($"PlaylistFsScanner: Total find {itemList.Count} items. Usage {total}.");
                break;
            }
        });
        var subTree = ScanDir(pathRoot, pathRoot, maxThread, itemList);
        items = itemList.ToArray();
        tree = new SourceTree(
            fullPath: pathRoot,
            dirs: subTree.Dirs,
            files: subTree.Files);
        logger.Debug(() => $"Playlist Complete Scanning Path: {pathRoot}");
        scanCompleteCts.Cancel();
        monitorThread.Wait();
    }

    private static string GetTimeUsageString(TimeSpan time)
    {
        if (time.TotalMinutes >= 1)
            return $"{(int)time.TotalMinutes}m {time.Seconds + time.Milliseconds / 1000.0:F1}s";
        return $"{time.TotalSeconds:F1}s";
    }

    private SourceSubTree ScanDir(
        string pathRoot,
        string pathScan,
        int maxThread,
        List<SourceItem> addToItems)
    {
        var subTree = new SourceSubTree(
            relativePath: Path.GetRelativePath(pathRoot, pathScan),
            dirname: Path.GetFileName(pathScan));

        Parallel.ForEach(
            Directory.GetFiles(pathRoot),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = maxThread
            },
            pathFile =>
            {
                var item = CreateSourceItem(pathRoot, pathFile);
                addToItems.Add(item);
                subTree.Files.Add(item);
                logger.Debug(() => $"Playlist Find File: {pathFile}");
            });

        foreach (var pathDir in Directory.GetDirectories(pathScan))
        {
            var item = CreateSourceItem(pathRoot, pathDir);
            addToItems.Add(item);
            var subTreeInter = ScanDir(pathRoot, pathDir, maxThread, addToItems);
            subTree.Dirs.Add(subTreeInter);
            logger.Debug(() => $"Playlist Find Dir: {pathDir}");
        }

        return subTree;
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
