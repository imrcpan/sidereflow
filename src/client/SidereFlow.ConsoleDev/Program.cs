using System.Text.Json;
using SidereFlow.Core.Playlist;
using SidereFlow.Infra.Logging;

const string pathPlaylistDev = "D:\\Music\\Music Dev Test";

var logger = new Logger();

logger.Info($"Using playlist <{pathPlaylistDev}>.");

var playlistScanner = new PlaylistFsScanner(logger);

playlistScanner.Scan(pathPlaylistDev, 30,
    out var playlistItems, out var playlistTree);

var json = JsonSerializer.Serialize(
    playlistItems, SourceTypesContext.Default.SourceItemArray);

logger.Info($"Get json {json}.");
