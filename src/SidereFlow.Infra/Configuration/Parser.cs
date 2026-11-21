namespace SidereFlow.Infra.Configuration;

public static class Parser
{
    public static bool TryParseBool(string value, out bool result)
    {
        var valueLower = value.Trim().ToLower();
        if (valueLower == "true" || valueLower == "1")
        {
            result = true;
            return true;
        }
        if (valueLower == "false" || valueLower == "0")
        {
            result = false;
            return true;
        }
        result = false;
        return false;
    }
}
