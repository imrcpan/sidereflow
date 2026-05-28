using FFmpeg.AutoGen;

namespace SidereFlow.Media.Tests.FFmpeg;

public sealed class FFmpegTestContext : IDisposable
{
    public string TempDirectory { get; }
    public string Mono16kWavePath { get; }
    public string Stereo48kWavePath { get; }

    public FFmpegTestContext()
    {
        EnsureNativeLibrariesAvailable();

        TempDirectory = Path.Combine(
            Path.GetTempPath(),
            "SidereFlow.Media.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(TempDirectory);

        Mono16kWavePath = WaveTestFileFactory.CreatePcm16Wave(
            Path.Combine(TempDirectory, "mono-16k.wav"),
            sampleRate: 16000,
            channels: 1,
            duration: TimeSpan.FromMilliseconds(300),
            frequencyHz: 440.0);

        Stereo48kWavePath = WaveTestFileFactory.CreatePcm16Wave(
            Path.Combine(TempDirectory, "stereo-48k.wav"),
            sampleRate: 48000,
            channels: 2,
            duration: TimeSpan.FromMilliseconds(300),
            frequencyHz: 660.0);
    }

    public static void EnsureNativeLibrariesAvailable()
    {
        try
        {
            // On Linux, point AutoGen at the directory containing the .so files
            // copied next to the test assembly by the build (see .csproj NativeLibs target).
            if (OperatingSystem.IsLinux())
            {
                var assemblyDir = Path.GetDirectoryName(typeof(FFmpegTestContext).Assembly.Location)!;
                ffmpeg.RootPath = assemblyDir;
            }

            DynamicallyLoadedBindings.Initialize();
            _ = ffmpeg.avutil_version();
        }
        catch (Exception ex) when (
            ex is DllNotFoundException or
            BadImageFormatException or
            EntryPointNotFoundException or
            TypeInitializationException or
            NotSupportedException)
        {
            throw new InvalidOperationException(
                "System FFmpeg native libraries are required for SidereFlow.Media FFmpeg tests. " +
                "Ensure compatible libavutil, libavcodec, libavformat and libswresample libraries are installed " +
                "and discoverable by FFmpeg.AutoGen.",
                ex);
        }
    }

    public void Dispose()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(TempDirectory) && Directory.Exists(TempDirectory))
                Directory.Delete(TempDirectory, recursive: true);
        }
        catch
        {
        }
    }
}
