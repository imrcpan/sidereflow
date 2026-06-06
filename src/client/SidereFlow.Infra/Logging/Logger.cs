using SidereFlow.Infra.Configuration;
using SidereFlow.Infra.Environment;

namespace SidereFlow.Infra.Logging;

public class Logger : ILogger
{
    private readonly string pathLog;
    private readonly bool enableConsole;
    private readonly bool enableDebug;
    private readonly bool enableInfo;

    public Logger()
    {
        string pathBase;
        if (EnvConfig.DataDir.TryRead(out var pathBaseConfig)
            && !string.IsNullOrWhiteSpace(pathBaseConfig))
        {
            pathBase = pathBaseConfig.Trim();
        }
        else
        {
            pathBase = "./data";
        }

        if (!Directory.Exists(pathBase))
            Directory.CreateDirectory(pathBase);

        pathLog = Path.Combine(pathBase, "log.txt");

        if (EnvConfig.LogConsoleEnable.TryRead(out var enableConsoleConfig)
            && Parser.TryParseBool(enableConsoleConfig, out var enableParsed))
        {
            enableConsole = enableParsed;
        }
        else
        {
            enableConsole = false;
        }

        if (EnvConfig.LogLevel.TryRead(out var levelConfig))
        {
            var levelConfigLower = levelConfig.Trim().ToLower();
            if (levelConfigLower == "debug")
            {
                enableDebug = true;
                enableInfo = true;
            }
            else if (levelConfigLower == "info")
            {
                enableDebug = true;
                enableInfo = true;
            }
            else if (levelConfigLower
                     is "warn" or "warning"
                     or "err" or "error")
            {
                enableDebug = false;
                enableInfo = false;
            }
            else
            {
                enableDebug = false;
                enableInfo = true;
            }
        }
        else
        {
            enableDebug = false;
            enableInfo = true;
        }
    }

    private static string UtcTimeNow()
    {
        return DateTime.UtcNow.ToString("O");
    }

    public void Debug(Func<string> message)
    {
        if (!enableDebug)
            return;
        var fmt = $"{UtcTimeNow()} [DEBUG] {message.Invoke()}";
        SafeWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            SafeWriter.ConsoleWriteLine(fmt);
        }
    }

    public void Debug(string message)
    {
        if (!enableDebug)
            return;
        var fmt = $"{UtcTimeNow()} [DEBUG] {message}";
        SafeWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            SafeWriter.ConsoleWriteLine(fmt);
        }
    }

    public void Info(string message)
    {
        if (!enableInfo)
            return;
        var fmt = $"{UtcTimeNow()} [INFO ] {message}";
        SafeWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            const ConsoleColor color = ConsoleColor.Green;
            SafeWriter.ConsoleColorfulWriteLine(fmt, color);
        }
    }

    public void Warn(string message)
    {
        var fmt = $"{UtcTimeNow()} [WARN ] {message}";
        SafeWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            const ConsoleColor color = ConsoleColor.Yellow;
            SafeWriter.ConsoleColorfulWriteLine(fmt, color);
        }
    }

    public void Error(string message)
    {
        var fmt = $"{UtcTimeNow()} [ERROR] {message}";
        SafeWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            const ConsoleColor color = ConsoleColor.Red;
            SafeWriter.ConsoleColorfulWriteLine(fmt, color);
        }
    }

    public void Fatal(string message)
    {
        var fmt = $"{UtcTimeNow()} [FATAL] {message}";
        SafeWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            const ConsoleColor color = ConsoleColor.Red;
            SafeWriter.ConsoleColorfulWriteLine(fmt, color);
        }
    }
}
