namespace SidereFlow.Infra.Environment;

public class EnvConfigItem(string key)
{
    public bool TryRead(out string value)
    {
        if (EnvConfigLoader.TryRead(key.ToUpper(), out value))
            return true;
        if (EnvConfigLoader.TryRead(key.ToLower(), out value))
            return true;
        return false;
    }
}
