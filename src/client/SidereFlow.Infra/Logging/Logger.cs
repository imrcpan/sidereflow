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

        pathLog = Path.Combine(pathBase, "app.log");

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
                enableDebug = false;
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

        LogFileInit();
    }

    private void LogFileInit()
    {
        var pathLast = pathLog + ".last";
        if (File.Exists(pathLast))
            File.Delete(pathLast);
        if (File.Exists(pathLog))
            File.Move(pathLog, pathLast);
        Info("Logger initialized.");
    }

    public string ReadLog()
    {
        return File.ReadAllText(pathLog);
    }

    private static string UtcTimeStr(DateTime? time = null)
    {
        return (time ?? DateTime.UtcNow).ToString("MMddHHmmss");
    }

    public void Debug(Func<string> message)
    {
        if (!enableDebug)
            return;
        var fmt = $"DBG {UtcTimeStr()} {message.Invoke()}";
        LogWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            LogWriter.ConsoleWriteLine(fmt);
        }
    }

    public void Debug(string message)
    {
        if (!enableDebug)
            return;
        var fmt = $"DBG {UtcTimeStr()} {message}";
        LogWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            LogWriter.ConsoleWriteLine(fmt);
        }
    }

    public void Info(string message)
    {
        if (!enableInfo)
            return;
        var fmt = $"INF {UtcTimeStr()} {message}";
        LogWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            const ConsoleColor color = ConsoleColor.Green;
            LogWriter.ConsoleColorfulWriteLine(fmt, color);
        }
    }

    public void Warn(string message)
    {
        var fmt = $"WRN {UtcTimeStr()} {message}";
        LogWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            const ConsoleColor color = ConsoleColor.Yellow;
            LogWriter.ConsoleColorfulWriteLine(fmt, color);
        }
    }

    private readonly List<(DateTime, string)> errors = [];

    public List<(DateTime, string)> GetErrors()
    {
        return errors;
    }

    public bool HasErrors()
    {
        return errors.Count > 0;
    }

    public void ClearErrors()
    {
        errors.Clear();
    }

    public void Error(string message)
    {
        var time = DateTime.UtcNow;
        errors.Add((time, message));
        var fmt = $"ERR {UtcTimeStr(time)} {message}";
        LogWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            const ConsoleColor color = ConsoleColor.Red;
            LogWriter.ConsoleColorfulWriteLine(fmt, color);
        }
    }

    public void Fatal(string message)
    {
        var time = DateTime.UtcNow;
        errors.Add((time, message));
        var fmt = $"FTL {UtcTimeStr(time)} {message}";
        LogWriter.FileWriteLine(pathLog, fmt);
        if (enableConsole)
        {
            const ConsoleColor color = ConsoleColor.Red;
            LogWriter.ConsoleColorfulWriteLine(fmt, color);
        }
    }
}
