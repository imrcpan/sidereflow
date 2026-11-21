using File = TagLib.File;

namespace SidereFlow.MediaSource.Drivers;

internal static class InfoReader
{
    public static bool IsExtensionAudio(string extension)
    {
        return extension is "flac" or "mp3" or "ogg" or "aac" or "wav" or "m4a" or "wma";
    }

    private class AudioFileAbstraction(HeadReaderStream stream) : File.IFileAbstraction
    {
        public void CloseStream(Stream stream)
        {
        }

        public string Name { get; } = string.Empty;
        public Stream ReadStream { get; } = stream;
        public Stream WriteStream { get; } = Stream.Null;
    }

    public static File LoadAudioInfo(HeadReaderStream stream, string extension)
    {
        var file = new AudioFileAbstraction(stream);
        return extension switch
        {
            "flac" => new TagLib.Flac.File(file, TagLib.ReadStyle.Average),
            "mp3" => new TagLib.Mpeg.AudioFile(file, TagLib.ReadStyle.Average),
            "ogg" => new TagLib.Ogg.File(file, TagLib.ReadStyle.Average),
            "aac" => new TagLib.Aac.File(file, TagLib.ReadStyle.Average),
            "wav" => new TagLib.Riff.File(file, TagLib.ReadStyle.Average),
            "m4a" => new TagLib.Mpeg4.File(file, TagLib.ReadStyle.Average),
            "wma" => new TagLib.Asf.File(file, TagLib.ReadStyle.Average),
            _ => throw new NotSupportedException($"Format of audio <{file}> is not supported."),
        };
    }
}
