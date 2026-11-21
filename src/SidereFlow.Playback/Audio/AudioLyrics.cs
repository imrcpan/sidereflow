using SidereFlow.Infra.Logging;

namespace SidereFlow.Playback.Audio;

internal class AudioLyrics(string filepath)
{
    private static readonly Logger logger = Logger.GetDefault();

    public static AudioLyrics? TryParse(string filepath)
    {
        try
        {
            var lyrics = new AudioLyrics(filepath);
            if (lyrics.Lyrics.Length == 0)
                throw new FormatException("Lrc file has no valid content.");
            return lyrics;
        }
        catch (Exception ex)
        {
            logger.Info($"Cannot parse lyrics file <{filepath}>: {ex.Message}");
            return null;
        }
    }

    private readonly LyricLine[] lyrics = LrcParser.Parse(filepath);
    public LyricLine[] Lyrics => lyrics;

    public int CurrentIndex { get; private set; } = -1;

    public void Seek(TimeSpan time)
    {
        if (CurrentIndex >= 0 &&
            time >= lyrics[CurrentIndex].StartTime)
        {
            CurrentIndex = SeekForward(time);
            return;
        }
        CurrentIndex = SeekGlobal(time);
    }

    private int SeekGlobal(TimeSpan time)
    {
        for (var i = 0; i < lyrics.Length; i++)
        {
            if (i == lyrics.Length - 1)
                return i;
            if (lyrics[i + 1].StartTime > time)
                return i;
        }
        return -1;
    }

    private int SeekForward(TimeSpan time)
    {
        var start = CurrentIndex;
        if (start < 0)
            start = 0;
        for (var i = start; i < lyrics.Length; i++)
        {
            if (i == lyrics.Length - 1)
                return i;
            if (lyrics[i + 1].StartTime > time)
                return i;
        }
        return -1;
    }
}
