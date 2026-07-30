using System.Globalization;
using SidereFlow.Infra.Logging;
using File = TagLib.File;

namespace SidereFlow.Core.Playlist;

public class AudioFileInfo
{
    public static bool IsExtensionAudio(string extension)
    {
        return extension is "flac" or "mp3" or "ogg" or "aac" or "wav" or "m4a" or "wma";
    }

    public static File LoadAudioFile(string path, string extension)
    {
        return extension switch
        {
            "flac" => new TagLib.Flac.File(path),
            "mp3" => new TagLib.Mpeg.AudioFile(path),
            "ogg" => new TagLib.Ogg.File(path),
            "aac" => new TagLib.Aac.File(path),
            "wav" => new TagLib.Riff.File(path),
            "m4a" => new TagLib.Mpeg4.File(path),
            "wma" => new TagLib.Asf.File(path),
            _ => throw new NotSupportedException($"Format of audio <{path}> is not supported."),
        };
    }
}
