namespace SidereFlow.Infra.Environment;

public static class EnvConfig
{
    public static void AddArgConfig(Dictionary<string, string> args)
    {
        EnvConfigLoader.AddArgConfig(args);
    }

    public static readonly EnvConfigItem DataDir
        = new("data_dir");

    public static readonly EnvConfigItem LogLevel
        = new("log_level");

    public static readonly EnvConfigItem LogConsoleEnable
        = new("log_console_enable");
}
