using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace SidereFlow.Infra.Performance;

public class PerfItem
{
    // unit: ms
    private double min = double.MaxValue;
    private double max = double.MinValue;
    private double total = 0;
    private ulong count = 0;

    public double Average => count == 0 ? -1 : total / count;
    public double Min => min == double.MaxValue ? -1 : min;
    public double Max => max == double.MinValue ? -1 : max;
    public double Total => total;
    public ulong Count => count;

    private long start = 0;

    public void Start()
    {
        start = Stopwatch.GetTimestamp();
    }

    public void End()
    {
        var end = Stopwatch.GetTimestamp();
        var usage = end - start;
        var ms = usage * 1000.0 / Stopwatch.Frequency;
        total += ms;
        if (ms > max)
            max = ms;
        if (ms < min)
            min = ms;
        count++;
    }
}

public static class PerfMeasurer
{
    private static readonly ConcurrentDictionary<string, PerfItem> items = [];

    public static PerfItem Get(string name)
    {
        if (items.TryGetValue(name, out var value))
            return value;
        items[name] = new PerfItem();
        return items[name];
    }

    public static List<string> GenTextReport()
    {
        var text = new List<string>();
        foreach (var (key, item) in items)
        {
            if (item.Count == 0)
                continue;
            var sb = new StringBuilder();
            sb.AppendLine(key);
            sb.AppendLine($"> min {item.Min:F2} ms; max {item.Max:F2} ms; total {item.Total:F2} ms;");
            sb.AppendLine($"> average {item.Average:F2} ms; count {item.Count};");
            text.Add(sb.ToString());
        }
        return text;
    }
}
