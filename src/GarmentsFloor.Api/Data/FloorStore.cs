namespace GarmentsFloor.Api.Data;

/// <summary>
/// Holds the factory in memory and lets one caller in at a time, so two scanners can never both take the last
/// pieces of a bundle. Everything is lost on restart: SQL Server takes this class's place, with a transaction for the lock.
/// </summary>
public sealed class FloorStore(FloorData data)
{
    private readonly Lock _gate = new();

    public T Use<T>(Func<FloorData, T> work)
    {
        lock (_gate) return work(data);
    }
}
