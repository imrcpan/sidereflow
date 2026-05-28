namespace SidereFlow.Media.Tests.FFmpeg;

[CollectionDefinition(Name)]
public sealed class FFmpegNativeCollection : ICollectionFixture<FFmpegTestContext>
{
    public const string Name = "FFmpegNative";
}
