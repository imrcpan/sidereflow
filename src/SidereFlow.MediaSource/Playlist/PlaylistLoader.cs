using System.Diagnostics;
using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;
using SidereFlow.MediaSource.Drivers;
using SidereFlow.MediaSource.Types;
using TagLib.Riff;

namespace SidereFlow.MediaSource.Playlist;

public readonly record struct PlaylistSource(
    List<SourceItem> Items,
    SourceTree Tree,
    PlaylistSearch Search);

public class PlaylistLoader(PlaylistConfig config) : IDisposable
{
    private readonly Logger logger = Logger.GetDefault();
    private IDriver driver = CreateDriver(config);

    public IDriver Driver => driver;
    public PlaylistDriverType DriverType => config.DriverType;

    private static IDriver CreateDriver(PlaylistConfig config)
    {
        return config.DriverType switch
        {
            PlaylistDriverType.LocalFs => new LocalFsDriver(config.Path),
            PlaylistDriverType.WebDav => new DavDriver(),
            PlaylistDriverType.Smb => new SmbDriver(),
            PlaylistDriverType.S3 => new S3Driver(),
            _ => throw new NotSupportedException(),
        };
    }

    private readonly Lock sourceLock = new();
    private List<SourceItem> _items = [];
    private SourceTree _tree = new(string.Empty);
    private PlaylistSearch _search = new();

    public PlaylistSource GetSource()
    {
        lock (sourceLock)
        {
            return new PlaylistSource(_items, _tree, _search);
        }
    }

    public void UpdateConfig(PlaylistConfig newConfig)
    {
        driver = CreateDriver(newConfig);
    }

    public Task FullScanAsync(int maxThread)
    {
        return Task.Run(() => FullScan(maxThread));
    }

    private readonly PerfItem perfFullScan = PerfMeasurer.Get(
        "SidereFlow.MediaSource.Playlist.FullScan");

    private void FullScan(int maxThread)
    {
        perfFullScan.Start();
        logger.Info($"Playlist <{config.Name}> FullScan Start: Target is <{config.Path}>.");
        var start = Stopwatch.GetTimestamp();
        var newItems = new List<SourceItem>();
        var newTree = FullScanDir("./", newItems, maxThread);
        var newSearch = new PlaylistSearch();
        newSearch.Build(newItems);
        lock (sourceLock)
        {
            _items = newItems;
            _tree = newTree;
            _search = newSearch;
        }
        var end = Stopwatch.GetTimestamp();
        var usage = end - start;
        var ms = usage * 1000.0 / Stopwatch.Frequency;
        var mediaCount = newItems.Count(x => x.Type.IsMedia());
        logger.Info($"Playlist <{config.Name}> FullScan Complete: "
                    + $"Find {mediaCount} media items. Usage {ms:F2} ms.");
        perfFullScan.End();
    }

    private SourceTree FullScanDir(
        string relativePath, List<SourceItem> itemsAppend, int maxThread)
    {
        var results = TryScanDir(relativePath, maxThread);
        itemsAppend.AddRange(results);
        var newTree = new SourceTree(relativePath);
        newTree.Files.AddRange(results);
        foreach (var result in results)
        {
            if (result.Type != SourceType.Dir)
                continue;
            var subTree = FullScanDir(result.RelativePath, itemsAppend, maxThread);
            newTree.Dirs.Add(subTree);
        }
        return newTree;
    }

    private List<SourceItem> TryScanDir(string relativePath, int maxThread)
    {
        FsObj[] fsObjGroup;
        try
        {
            fsObjGroup = driver.ReadDir(relativePath);
        }
        catch (Exception ex)
        {
            logger.Error($"Failed when reading dir <{relativePath}>: {ex.Message}");
            return [];
        }
        var results = new List<SourceItem>();
        var resultLock = new Lock();
        Parallel.ForEach(
            fsObjGroup,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = maxThread
            },
            fsObj =>
            {
                var path = Path.Combine(relativePath, fsObj.Name);
                try
                {
                    var result = fsObj.IsDir
                        ? CreateDirSource(path)
                        : CreateFileSource(path);
                    if (result.Type == SourceType.Other)
                        return;
                    lock (resultLock)
                    {
                        results.Add(result);
                    }
                }
                catch (Exception ex)
                {
                    logger.Error($"Failed when reading file <{path}>: {ex.Message}");
                }
            });
        return results;
    }

    private SourceItem CreateDirSource(string relativePath)
    {
        return new SourceItem(
            Type: SourceType.Dir,
            RelativePath: relativePath,
            Filename: Path.GetFileName(relativePath),
            Extension: string.Empty,
            FileSize: -1,
            Title: string.Empty,
            Author: string.Empty,
            Album: string.Empty);
    }

    private SourceItem CreateFileSource(string relativePath)
    {
        var filename = Path.GetFileNameWithoutExtension(relativePath);
        var extension = Path.GetExtension(relativePath).TrimStart('.').ToLower();
        var fileSize = driver.GetFileSize(relativePath);
        if (extension is "mp4" or "mkv" or "avi" or "mov" or "wmv" or "webm")
        {
            return new SourceItem(
                Type: SourceType.Video,
                RelativePath: relativePath,
                Filename: filename,
                Extension: extension,
                FileSize: fileSize,
                Title: string.Empty,
                Author: string.Empty,
                Album: string.Empty);
        }
        if (InfoReader.IsExtensionAudio(extension))
        {
            var title = string.Empty;
            var author = string.Empty;
            var album = string.Empty;
            try
            {
                var stream = new HeadReaderStream(driver, relativePath, fileSize);
                var file = InfoReader.LoadAudioInfo(stream, extension);
                title = file.Tag.Title ?? string.Empty;
                author = file.Tag.FirstPerformer ?? string.Empty;
                album = file.Tag.Album ?? string.Empty;
            }
            catch (Exception ex)
            {
                var error = $"Error when parsing metadata of file <{relativePath}>: {ex.Message}";
                logger.Error(error);
            }
            return new SourceItem(
                Type: SourceType.Audio,
                RelativePath: relativePath,
                Filename: filename,
                Extension: extension,
                FileSize: fileSize,
                Title: title,
                Author: author,
                Album: album);
        }
        if (extension is "lrc")
        {
            return new SourceItem(
                Type: SourceType.Lyrics,
                RelativePath: relativePath,
                Filename: filename,
                Extension: extension,
                FileSize: fileSize,
                Title: string.Empty,
                Author: string.Empty,
                Album: string.Empty);
        }
        if (extension is "srt")
        {
            return new SourceItem(
                Type: SourceType.Subtitle,
                RelativePath: relativePath,
                Filename: filename,
                Extension: extension,
                FileSize: fileSize,
                Title: string.Empty,
                Author: string.Empty,
                Album: string.Empty);
        }
        return new SourceItem(
            Type: SourceType.Other,
            RelativePath: relativePath,
            Filename: filename,
            Extension: extension,
            FileSize: fileSize,
            Title: string.Empty,
            Author: string.Empty,
            Album: string.Empty);
    }

    public void Dispose()
    {
        driver.Dispose();
        GC.SuppressFinalize(this);
    }
}
