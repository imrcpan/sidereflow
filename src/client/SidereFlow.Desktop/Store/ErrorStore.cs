using System;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace SidereFlow.Desktop.Store;

public readonly struct ErrorEvent(DateTimeOffset time, string message)
{
    public readonly DateTimeOffset Time = time;
    public readonly string Message = message;
}

public class ErrorStore
{
    private readonly Channel<ErrorEvent> store = Channel.CreateUnbounded<ErrorEvent>();

    public void NewError(string message)
    {
        store.Writer.TryWrite(
            new ErrorEvent(DateTimeOffset.UtcNow, message));
    }

    public ValueTask NewErrorAsync(string message)
    {
        return store.Writer.WriteAsync(
            new ErrorEvent(DateTimeOffset.UtcNow, message));
    }
}
