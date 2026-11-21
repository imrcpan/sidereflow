using System.Text.Json.Serialization;

namespace SidereFlow.MediaSource.Types;

[JsonSerializable(typeof(PlaylistGroup))]
[JsonSerializable(typeof(PlaylistConfig))]
[JsonSerializable(typeof(PlaylistDriverType))]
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

public enum PlaylistDriverType
{
    LocalFs = 0,
    WebDav = 1,
    Smb = 2,
    S3 = 3,
}

internal class PlaylistGroup
{
    public required string Id { get; set; }
    public required List<string> Configs { get; set; }
}

public class PlaylistConfig
{
    public required string Id { get; set; }
    public required PlaylistDriverType DriverType { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required string Path { get; set; }
    public required DateTimeOffset CreateTimeUtc { get; set; }
    public required DateTimeOffset EditTimeUtc { get; set; }
}
