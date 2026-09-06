using System.Text.Json.Serialization;

namespace SidereFlow.MediaLibrary.Types;

[JsonSerializable(typeof(PlaylistGroup))]
[JsonSerializable(typeof(PlaylistConfig))]
[JsonSerializable(typeof(PlaylistType))]
[JsonSerializable(typeof(List<PlaylistConfig>))]
[JsonSerializable(typeof(PlaylistConfig[]))]
[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Default,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
internal partial class PlaylistJsonContext : JsonSerializerContext
{
}

internal class PlaylistGroup
{
    public required string Id { get; set; }
    public required List<string> Configs { get; set; }
}

public enum PlaylistType
{
    LocalFs = 0,
    WebDav = 1,
    Smb = 2,
}

public class PlaylistConfig
{
    public required string Id { get; set; }
    public required PlaylistType Type { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required string Path { get; set; }
    public required DateTimeOffset CreateTimeUtc { get; set; }
    public required DateTimeOffset EditTimeUtc { get; set; }
}
