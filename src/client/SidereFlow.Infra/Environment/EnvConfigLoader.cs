namespace SidereFlow.Infra.Environment;

internal static class EnvConfigLoader
{
    private static readonly Dictionary<string, string> argConfig = [];

    public static void AddArgConfig(Dictionary<string, string> args)
    {
        foreach (var arg in args)
        {
            argConfig[arg.Key] = arg.Value;
        }
    }

    public static bool TryRead(string key, out string value)
    {
        if (argConfig.TryGetValue(key, out var argValue))
        {
            value = argValue;
            return true;
        }
        var envValue = System.Environment.GetEnvironmentVariable(key);
        if (envValue != null)
        {
            value = envValue;
            return true;
        }
        value = string.Empty;
        return false;
    }
}
