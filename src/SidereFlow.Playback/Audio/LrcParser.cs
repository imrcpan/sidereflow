using System.Text.RegularExpressions;

namespace SidereFlow.Playback.Audio;

public class LyricLine(TimeSpan startTime, string? text)
{
    public TimeSpan StartTime { get; } = startTime;
    public string? Text { get; } = text;

    public static LyricLine Empty { get; } = new(TimeSpan.Zero, string.Empty);
}

public class LrcParser
{
    public static LyricLine[] Parse(string filepath)
    {
        var lines = File.ReadAllLines(filepath);
        var results = new List<LyricLine>();
        foreach (var line in lines)
        {
            if (TryParseLrcLine(line.Trim(), out var result))
                results.Add(result);
        }
        return results.ToArray();
    }

    private static bool TryParseLrcLine(string line, out LyricLine result)
    {
        int end = line.IndexOf(']');
        if (line.Length < 2 || line[0] != '[' || end < 0)
        {
            result = LyricLine.Empty;
            return false;
        }
        var time = ParseLyricTime(line.AsSpan(1, end - 1));
        if (time == null)
        {
            result = LyricLine.Empty;
            return false;
        }
        var text = line.Substring(end + 1);
        result = new LyricLine(
            startTime: time.Value,
            text: text);
        return true;
    }

    private static TimeSpan? ParseLyricTime(ReadOnlySpan<char> time)
    {
        // idx 01 2 34 5 67
        //     11 : 22 . 33
        if (time.Length != 8
            || time[2] != ':'
            || time[5] != '.')
            return null;

        var min10 = time[0] - '0';
        var min1 = time[1] - '0';
        var sec10 = time[3] - '0';
        var sec1 = time[4] - '0';
        var cs10 = time[6] - '0';
        var cs1 = time[7] - '0';

        if ((uint)min10 > 9 || (uint)min1 > 9 ||
            (uint)sec10 > 5 || (uint)sec1 > 9 ||
            (uint)cs10 > 9 || (uint)cs1 > 9)
            return null;

        var min = min10 * 10 + min1;
        var sec = sec10 * 10 + sec1;
        var ms = (cs10 * 10 + cs1) * 10;
        return new TimeSpan(
            days: 0,
            hours: 0,
            minutes: min,
            seconds: sec,
            milliseconds: ms);
    }
}
