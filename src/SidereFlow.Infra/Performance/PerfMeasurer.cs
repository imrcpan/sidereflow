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
    private double latest = -1;

    public double Average => count == 0 ? -1 : total / count;
    public double Min => min == double.MaxValue ? -1 : min;
    public double Max => max == double.MinValue ? -1 : max;
    public double Total => total;
    public ulong Count => count;
    public double Latest => latest;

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
        latest = ms;
        if (ms > max)
            max = ms;
        if (ms < min)
            min = ms;
        count++;
    }
}

public class RealTimeFPS
{
    private readonly Stopwatch stopwatch = new Stopwatch();

    private int frameCount;
    private double fps;
    private bool paused = true;

    public void Record()
    {
        if (paused)
        {
            stopwatch.Restart();
            frameCount = 0;
            paused = false;
        }

        frameCount++;

        if (stopwatch.Elapsed.TotalSeconds >= 0.5)
        {
            fps = frameCount / stopwatch.Elapsed.TotalSeconds;

            frameCount = 0;
            stopwatch.Restart();
        }
    }

    public void Pause()
    {
        if (paused)
            return;

        stopwatch.Stop();
        paused = true;
    }

    public double GetValue()
    {
        return fps;
    }
}

public static class PerfMeasurer
{
    private static readonly ConcurrentDictionary<string, PerfItem> items = [];
    private static readonly ConcurrentDictionary<string, RealTimeFPS> fps = [];

    public static PerfItem Get(string name)
    {
        if (items.TryGetValue(name, out var value))
            return value;
        items[name] = new PerfItem();
        return items[name];
    }

    public static RealTimeFPS RealTimeFPS(string name)
    {
        if (fps.TryGetValue(name, out var value))
            return value;
        fps[name] = new RealTimeFPS();
        return fps[name];
    }

    public static List<string> GenTextReport()
    {
        var text = new List<string>();
        var itemOrdered = items.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, item) in itemOrdered)
        {
            if (item.Count == 0)
                continue;
            var sb = new StringBuilder();
            sb.AppendLine(key);
            sb.AppendLine($"> min {item.Min:F2} ms; max {item.Max:F2} ms; total {item.Total:F2} ms;");
            sb.AppendLine($"> average {item.Average:F2} ms; latest {item.Latest:F2} ms; count {item.Count};");
            text.Add(sb.ToString());
        }
        var fpsOrdered = fps.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, item) in fpsOrdered)
        {
            var value = item.GetValue();
            if (value == 0)
                continue;
            var sb = new StringBuilder();
            sb.AppendLine(key);
            sb.AppendLine($"> fps {value:F2} hz");
            text.Add(sb.ToString());
        }
        text.Add(GenGcReport());
        text.Add(GenThreadReport());
        text.Add(GenThreadPoolReport());
        return text;
    }

    private static string GenGcReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("SidereFlow.GC");
        var info = GC.GetGCMemoryInfo();
        var heap = (double)info.HeapSizeBytes / (1024 * 1024);
        sb.AppendLine($"> managed heap {heap:F2} MB");
        var fragment = (double)info.FragmentedBytes / (1024 * 1024);
        sb.AppendLine($"> fragment {fragment:F2} MB");
        var committed = (double)info.TotalCommittedBytes / (1024 * 1024);
        sb.AppendLine($"> committed {committed:F2} MB");
        sb.AppendLine($"> gen0 count {GC.CollectionCount(0)}");
        sb.AppendLine($"> gen1 count {GC.CollectionCount(1)}");
        sb.AppendLine($"> gen2 count {GC.CollectionCount(2)}");
        return sb.ToString();
    }

    private static string GenThreadReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("SidereFlow.Threads");
        using var process = Process.GetCurrentProcess();
        sb.AppendLine($"> process threads {process.Threads.Count}");
        return sb.ToString();
    }

    private static string GenThreadPoolReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("SidereFlow.ThreadPool");
        ThreadPool.GetAvailableThreads(
            out var workerAvailable,
            out var ioAvailable);
        ThreadPool.GetMaxThreads(
            out var workerMax,
            out var ioMax);
        sb.AppendLine($"> threads {ThreadPool.ThreadCount}");
        sb.AppendLine(
            $"> worker threads {workerMax - workerAvailable}/{workerMax}");
        sb.AppendLine(
            $"> io threads {ioMax - ioAvailable}/{ioMax}");
        sb.AppendLine(
            $"> pending work items {ThreadPool.PendingWorkItemCount}");
        sb.AppendLine(
            $"> completed work items {ThreadPool.CompletedWorkItemCount}");
        return sb.ToString();
    }
}
