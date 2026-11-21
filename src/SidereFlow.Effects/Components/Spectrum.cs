using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Aelian.FFT;
using SidereFlow.Infra.Logging;
using SidereFlow.Infra.Performance;

namespace SidereFlow.Effects.Components;

public class Spectrum : IEffectComponent
{
    private const int windowSize = 2048;
    public const int fftFreqCount = windowSize / 2 + 1;
    private const int windowBufferSize = windowSize * 4;
    private const int windowMaxOffset = windowBufferSize - windowSize;
    private int windowOffset = 0;
    private int dataOffset = -1;

    public int HopSize { get; set; } = 256;

    private readonly float[] winBuffer = new float[windowBufferSize];
    private readonly double[] winComputeBuffer = new double[windowSize];

    private readonly double[] dataFreq = new double[fftFreqCount];
    public double[] DataFreq => dataFreq;

    private readonly double[] latestDB = new double[fftFreqCount];
    public double[] LatestDB => latestDB;
    public readonly Lock LatestDBLock = new();

    private readonly byte[] imgBgra8888;
    public byte[] ImgBgra8888 => imgBgra8888;
    public readonly Lock ImgBgra8888Lock = new();

    private readonly int blockAlign;

    private static readonly Logger logger = Logger.GetDefault();
    private static bool fftInitialized = false;

    public const int fftMaxSampleStorage = 1025;

    private readonly float[] hannWindow;
    private readonly double hannWinGain;
    private readonly double hannScale;

    internal Spectrum(
        AudioFormat audioFormat)
    {
        blockAlign = audioFormat.BlockAlign;
        imgBgra8888 = new byte[fftFreqCount * fftMaxSampleStorage * 4];
        if (!fftInitialized)
        {
            fftInitialized = true;
            FastFourierTransform.Initialize();
        }
        for (var i = 0; i < fftFreqCount; i++)
        {
            var freq = (double)(i * audioFormat.SampleRate) / fftFreqCount;
            dataFreq[i] = freq;
        }
        ImgClear();
        hannWindow = new float[windowSize];
        double sum = 0;
        for (var i = 0; i < windowSize; i++)
        {
            var w = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (windowSize - 1));
            hannWindow[i] = (float)w;
            sum += w;
        }
        hannWinGain = sum / windowSize;
        hannScale = 1.0 / (windowSize * hannWinGain);
    }

    private readonly PerfItem perfProcessAligned = PerfMeasurer.Get(
        "SidereFlow.Effects.Components.Spectrum.ProcessAligned");

    public void ProcessAligned(Span<byte> dest, int desiredTimeoutMs)
    {
        perfProcessAligned.Start();
        var start = DateTimeOffset.UtcNow;
        var skipCompute = false;
        for (var i = 0; i < dest.Length; i += blockAlign)
        {
            var value = ReadBlock(dest.Slice(i, blockAlign));
            if (!skipCompute)
            {
                var current = DateTimeOffset.UtcNow;
                if ((current - start).TotalMilliseconds > desiredTimeoutMs)
                    skipCompute = true;
            }
            NextSample(value, skipCompute);
        }
        perfProcessAligned.End();
    }

    private static float ReadBlock(Span<byte> pcm)
    {
        var samples = MemoryMarshal.Cast<byte, float>(pcm);
        float sum = 0;
        foreach (var sample in samples)
        {
            sum += sample;
        }
        return sum / samples.Length;
    }

    private void ImgClear()
    {
        for (var i = 0; i < imgBgra8888.Length; i += 4)
        {
            imgBgra8888[i + 0] = 0;
            imgBgra8888[i + 1] = 0;
            imgBgra8888[i + 2] = 0;
            imgBgra8888[i + 3] = 255;
        }
    }

    public void Seek(TimeSpan time)
    {
        windowOffset = 0;
        dataOffset = -1;
        ImgClear();
    }

    private void NextSample(float value, bool skipCompute)
    {
        dataOffset += 1;
        winBuffer[dataOffset] = value;
        if (dataOffset < windowOffset + windowSize - 1)
            return;
        if (!skipCompute)
            NextWindow();
        var hopSize = HopSize;
        if (windowOffset + hopSize <= windowMaxOffset)
        {
            windowOffset += hopSize;
            return;
        }
        Array.Copy(winBuffer, windowOffset, winBuffer, 0, windowSize);
        windowOffset = 0;
        dataOffset = windowSize - 1;
    }

    const double imgMinDB = -100.0;
    const double imgMaxDB = -0;

    private void NextWindow()
    {
        ComputeDB();
        lock (ImgBgra8888Lock)
        {
            imgBgra8888.AsSpan(0, imgBgra8888.Length - fftFreqCount * 4)
                .CopyTo(imgBgra8888
                    .AsSpan(fftFreqCount * 4));
            for (var i = 0; i < fftFreqCount; i += 1)
            {
                var db = latestDB[i];
                var level = (db - imgMinDB) / (imgMaxDB - imgMinDB);
                level = Math.Clamp(level, 0.0, 1.0);
                level = Math.Pow(level, 1.2);
                WriteBgra8888(level, imgBgra8888.AsSpan(i * 4, 4));
            }
        }
    }

    private static void WriteBgra8888(
        double level,
        Span<byte> dest)
    {
        byte r;
        byte g;
        byte b;

        var x = level * 4.0;

        switch (x)
        {
            case < 1.0:
            {
                // Dark blue -> purple
                var t = x;

                r = (byte)(20 + t * 80);
                g = (byte)(10 + t * 20);
                b = (byte)(60 + t * 120);
                break;
            }

            case < 2.0:
            {
                // Purple -> magenta
                var t = x - 1.0;

                r = (byte)(100 + t * 120);
                g = (byte)(30 + t * 20);
                b = (byte)(180 - t * 50);
                break;
            }

            case < 3.0:
            {
                // Magenta -> orange
                var t = x - 2.0;

                r = 255;
                g = (byte)(50 + t * 170);
                b = (byte)(130 - t * 120);
                break;
            }

            default:
            {
                // Orange -> yellow white
                var t = x - 3.0;

                r = 255;
                g = (byte)(220 + t * 35);
                b = (byte)(10 + t * 180);
                break;
            }
        }

        dest[0] = b;
        dest[1] = g;
        dest[2] = r;
        dest[3] = 255;
    }

    private readonly PerfItem perfFFT = PerfMeasurer.Get(
        "SidereFlow.Effects.Components.Spectrum.FFT");

    private void ComputeDB()
    {
        for (var i = 0; i < windowSize; i++)
        {
            winComputeBuffer[i] = winBuffer[windowOffset + i] * hannWindow[i];
        }
        perfFFT.Start();
        FastFourierTransform.RealFFT(winComputeBuffer, forward: true);
        perfFFT.End();
        lock (LatestDBLock)
        {
            var dcMag = Math.Abs(winComputeBuffer[0]) / windowSize;
            var dcDB = 20 * Math.Log10(Math.Max(dcMag, 1e-10));
            latestDB[0] = dcDB;
            for (var i = 1; i < windowSize / 2; i++)
            {
                var real = winComputeBuffer[2 * i];
                var imag = winComputeBuffer[2 * i + 1];
                var mag = Math.Sqrt(real * real + imag * imag);
                mag *= 2; // Compensate for discarded negative-frequency bins.
                mag *= hannScale;
                var db = 20 * Math.Log10(Math.Max(mag, 1e-10));
                latestDB[i] = db;
            }
            var nyqMag = Math.Abs(winComputeBuffer[1]) / windowSize;
            var nyqDB = 20 * Math.Log10(Math.Max(nyqMag, 1e-10));
            latestDB[windowSize / 2] = nyqDB;
        }
    }
}
