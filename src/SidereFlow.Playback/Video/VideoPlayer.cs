using System.Diagnostics;
using System.Threading.Channels;
using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;
using SidereFlow.Playback.Decode;

namespace SidereFlow.Playback.Video;

public class VideoPlayer : IAsyncDisposable
{
    private static readonly Logger logger = Logger.GetDefault();
    private readonly VideoDecoder decoder;

    private readonly Func<TimeSpan> GetAudioCurrentTime;

    private volatile bool paused = false;
    private CancellationTokenSource? cts = null;
    private Task? decodeTask = null;

    private Action<FFmpegRgb888x>? frameRender;

    public Action<FFmpegRgb888x>? FrameRender
    {
        set => frameRender = value;
    }

    private readonly bool preDecode;

    internal VideoPlayer(
        MediaContext mediaContext,
        Action<FFmpegRgb888x>? frameRender,
        Func<TimeSpan> GetAudioCurrentTime,
        bool preDecode = true)
    {
        if (mediaContext.VideoStream == null)
            throw new NullReferenceException();
        decoder = new VideoDecoder(mediaContext, new DecoderPerf(
            PerfReadFrame: PerfMeasurer.Get(
                "SidereFlow.Playback.Video.DecoderReadFrame"),
            PerfReceiveFrame: PerfMeasurer.Get(
                "SidereFlow.Playback.Video.DecoderReceiveFrame"),
            PerfSendPacket: PerfMeasurer.Get(
                "SidereFlow.Playback.Video.DecoderSendPacket")));
        this.frameRender = frameRender;
        this.GetAudioCurrentTime = GetAudioCurrentTime;
        this.preDecode = preDecode;
    }

    public async Task StartAsync()
    {
        paused = false;
        if (decodeTask != null)
            return;
        await StopAsync();
        cts = new CancellationTokenSource();
        decodeTask = Task.Run(async () =>
        {
            logger.Info("VideoPlayer: Decode task start.");
            try
            {
                Task? worker = null;
                if (preDecode)
                    worker = Task.Run(() => FrameRenderWorker(cts.Token));
                await DecodeTask(cts.Token);
                if (worker != null)
                    await worker;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                logger.Error($"VideoPlayer DecodeTask Error: {ex}");
            }
            finally
            {
                logger.Info("VideoPlayer: Decode task exited.");
            }
        });
    }

    public void Pause()
    {
        paused = true;
    }

    private readonly PerfItem perfStopAwait = PerfMeasurer.Get(
        "SidereFlow.Playback.Video.DecodeTaskCancel");

    public async Task StopAsync()
    {
        perfStopAwait.Start();
        if (cts != null)
            await cts.CancelAsync();
        cts = null;
        if (decodeTask != null)
        {
            await decodeTask;
            perfStopAwait.End();
        }
        decodeTask = null;
    }

    private const int SeekPreSec = 0;

    public async Task SeekAsync(TimeSpan time, CancellationToken cancelToken)
    {
        await StopAsync();
        time -= TimeSpan.FromSeconds(SeekPreSec);
        if (time < TimeSpan.Zero)
            time = TimeSpan.Zero;
        decoder.Seek(time);
        seeking = true;
        seekingDropCount = 0;
        seekingComplete = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        seekingCancelToken = cancelToken;
        await StartAsync();
        await seekingComplete.Task;
        seekingComplete = null;
        seekingCancelToken = null;
        if (!cancelToken.IsCancellationRequested)
            logger.Info($"VideoPlayer: Skipped {seekingDropCount} frames for seeking.");
    }

    private readonly PerfItem perfDecode = PerfMeasurer.Get(
        "SidereFlow.Playback.Video.Decode");

    private readonly PerfItem perfGetVideoRgb888x = PerfMeasurer.Get(
        "SidereFlow.Playback.Video.GetVideoRgb888x");

    private readonly RealTimeFPS perfDecodeTaskFPS = PerfMeasurer.RealTimeFPS(
        "SidereFlow.Playback.Video.DecodeTask.FPS");

    private volatile bool seeking = false;
    private int seekingDropCount = 0;
    private CancellationToken? seekingCancelToken = null;
    private TaskCompletionSource<bool>? seekingComplete = null;

    private const int MaxAllowedLagMs = 120;

    private async Task DecodeTask(CancellationToken stopToken)
    {
        try
        {
            await DecodeTaskLoop(stopToken);
        }
        finally
        {
            if (seeking)
            {
                seeking = false;
                seekingComplete?.TrySetResult(true);
            }
        }
    }

    private async Task DecodeTaskLoop(CancellationToken stopToken)
    {
        FrameRenderTask? lastTask = null;
        while (true)
        {
            if (stopToken.IsCancellationRequested)
                break;
            if (decoder.EndOfStream)
                break;
            if (paused)
            {
                perfDecodeTaskFPS.Pause();
                await Task.Delay(15, stopToken);
                continue;
            }
            perfDecode.Start();
            decoder.Decode(out var frameTime, out var ffmpegFrame);
            perfDecode.End();
            var msWaitWarn = false;
            var current = GetAudioCurrentTime.Invoke();
            var msWait = (frameTime - current).TotalMilliseconds;
            if (seekingCancelToken != null &&
                seekingCancelToken.Value.IsCancellationRequested)
            {
                seeking = false;
                seekingComplete?.TrySetResult(true);
            }
            if (msWait < -MaxAllowedLagMs)
            {
                if (seeking)
                    seekingDropCount += 1;
                else
                    DropFrameWarn(msWait);
                continue;
            }
            if (seeking)
            {
                seeking = false;
                seekingComplete?.TrySetResult(true);
            }
            while (true)
            {
                if (stopToken.IsCancellationRequested)
                    break;
                if (paused)
                {
                    perfDecodeTaskFPS.Pause();
                    await Task.Delay(15, stopToken);
                    continue;
                }
                current = GetAudioCurrentTime.Invoke();
                msWait = (frameTime - current).TotalMilliseconds;
                if (msWait < 3)
                    break;
                if (!msWaitWarn && msWait > 1000)
                {
                    msWaitWarn = true;
                    logger.Warn($"VideoPlayer: Unexpected too long inter-frame interval: {msWait:F1} ms.");
                }
                await Task.Delay(5, stopToken);
            }
            if (stopToken.IsCancellationRequested)
                break;
            perfGetVideoRgb888x.Start();
            var ffmpegRgb888x = ffmpegFrame.GetVideoRgb888x();
            if (ffmpegRgb888x == null)
                continue;
            perfGetVideoRgb888x.End();
            perfDecodeTaskFPS.Record();
            if (!preDecode)
            {
                frameRender?.Invoke(ffmpegRgb888x.Value);
                continue;
            }
            if (lastTask != null)
                await lastTask.Complete.Task;
            var newTask = new FrameRenderTask(ffmpegRgb888x.Value);
            await frameRenderQueue.Writer.WriteAsync(newTask, stopToken);
            lastTask = newTask;
        }
        perfDecodeTaskFPS.Pause();
    }

    private readonly Channel<FrameRenderTask> frameRenderQueue = Channel.CreateBounded<FrameRenderTask>(1);

    private class FrameRenderTask(FFmpegRgb888x frame)
    {
        public readonly FFmpegRgb888x Frame = frame;

        public readonly TaskCompletionSource Complete =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private async Task FrameRenderWorker(CancellationToken stopToken)
    {
        await foreach (var frame in frameRenderQueue.Reader.ReadAllAsync(stopToken))
        {
            frameRender?.Invoke(frame.Frame);
            frame.Complete.SetResult();
        }
    }

    private int dropFrameCount = 0;
    private DateTimeOffset dropFrameLastWarn = DateTimeOffset.MinValue;

    private void DropFrameWarn(double msWait)
    {
        var now = DateTimeOffset.Now;
        if (now - dropFrameLastWarn > TimeSpan.FromSeconds(10))
        {
            dropFrameCount = 0;
        }
        dropFrameCount += 1;
        const int warnMinCount = 30;
        if (dropFrameCount < warnMinCount)
        {
            dropFrameLastWarn = now;
            return;
        }
        if (dropFrameCount > warnMinCount + 6)
        {
            if (dropFrameCount < warnMinCount + 9)
            {
                dropFrameLastWarn = now;
                logger.Warn($"Dropped Frame Warning: Too many warnings of frame drop.");
            }
            return;
        }
        dropFrameLastWarn = now;
        logger.Warn($"Dropped Frame Warning: Video frame dropped due to {msWait:F1} ms lag.");
    }

    private int disposed;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) != 0)
            return;

        await StopAsync();
        decoder.Dispose();

        GC.SuppressFinalize(this);
    }
}
