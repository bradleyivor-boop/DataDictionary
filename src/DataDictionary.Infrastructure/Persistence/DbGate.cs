namespace DataDictionary.Infrastructure.Persistence;

/// <summary>
/// A Blazor circuit shares one scoped DbContext, and a page can start a second operation (for example when navigation changes
/// two parameters at once) before the first finishes. EF Core forbids that, so each store runs one operation at a time through
/// this gate. Public store methods enter the gate once; their private helpers never do, so there is no re-entry.
/// </summary>
public sealed class DbGate : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task<T> RunAsync<T>(Func<Task<T>> operation)
    {
        await _lock.WaitAsync();
        try
        {
            return await operation();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RunAsync(Func<Task> operation)
    {
        await _lock.WaitAsync();
        try
        {
            await operation();
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();
}
