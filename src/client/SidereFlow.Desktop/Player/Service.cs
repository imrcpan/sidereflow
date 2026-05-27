using SidereFlow.Infra.Logging;

namespace SidereFlow.Desktop.Player;

public class Service
{
    public readonly Logger Logger;

    public Service()
    {
        Logger = new Logger();
    }
}
