using GarmentsFloor.Api.Services;

namespace GarmentsFloor.Api.Data;

public enum Change { Add, Update, Remove }
public sealed record RowChange(Change Kind, IRow Row);

/// <summary>Where the rows are kept. A commit saves all of its changes or none of them.</summary>
public interface IFloorDatabase
{
    /// <summary>Every row, in the order of <see cref="FloorData.LoadOrder"/>.</summary>
    IEnumerable<IRow> Load();
    void Commit(IReadOnlyList<RowChange> changes);
}

/// <summary>Whoever is behind the current request.</summary>
public interface IActor
{
    string Name { get; }
}

/// <summary>One piece of work that changes the factory. Memory and database get the same rows.</summary>
public sealed class FloorChange(FloorData data, string by, DateTimeOffset now)
{
    private readonly Dictionary<(Type, string), RowChange> _changes = [];

    public FloorData Data => data;
    public string By => by;
    public IReadOnlyList<RowChange> Changes => [.. _changes.Values];

    public T Add<T>(T row) where T : IRow
    {
        data.Add(row);
        // A new row may take the number of one removed a moment ago. The database then sees a changed row.
        var key = (row.GetType(), row.Key);
        _changes[key] = new(_changes.TryGetValue(key, out var earlier) && earlier.Kind == Change.Remove ? Change.Update : Change.Add, row);
        return row;
    }

    /// <summary>Says that a row already in memory was changed. A row added a moment ago stays an addition.</summary>
    public void Update(IRow row) => _changes.TryAdd((row.GetType(), row.Key), new(Change.Update, row));

    public void Remove(IRow row)
    {
        data.Remove(row);
        if (_changes.TryGetValue((row.GetType(), row.Key), out var earlier) && earlier.Kind == Change.Add) _changes.Remove((row.GetType(), row.Key));
        else _changes[(row.GetType(), row.Key)] = new(Change.Remove, row);
    }

    /// <summary>Notes the change for the activity list. The action is a code that the page puts into words.</summary>
    public void Note(string action, string subject, params object[] values) => Add(new AuditEntry
    {
        Id = data.Audit.Count == 0 ? 1 : data.Audit[^1].Id + 1, At = now, By = by, Action = action, Subject = subject,
        Values = [.. values.Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "")],
    });
}

/// <summary>
/// Lets one caller in at a time, so two scanners can never both take the last pieces of a bundle. Reads are
/// answered from memory. A change is only kept once the database has saved it.
/// </summary>
public sealed class FloorStore
{
    private readonly Lock _gate = new();
    private readonly IFloorDatabase _database;
    private readonly IActor _actor;
    private readonly IFloorClock _clock;
    private FloorData? _data;

    public FloorStore(IFloorDatabase database, IActor actor, IFloorClock clock)
    {
        (_database, _actor, _clock) = (database, actor, clock);
        _data = Read();
    }

    public T Use<T>(Func<FloorData, T> work)
    {
        lock (_gate) return work(_data ??= Read());
    }

    public T Change<T>(Func<FloorChange, T> work)
    {
        lock (_gate)
        {
            var change = new FloorChange(_data ??= Read(), _actor.Name, _clock.Now);
            var saved = false;
            try
            {
                var result = work(change);
                if (change.Changes.Count > 0) _database.Commit(change.Changes);
                saved = true;
                return result;
            }
            finally
            {
                // Memory may be ahead of the database now. Forget it, and read the truth again on the next call.
                if (!saved && change.Changes.Count > 0) _data = null;
            }
        }
    }

    private FloorData Read()
    {
        var data = new FloorData();
        foreach (var row in _database.Load()) data.Add(row);
        return data;
    }
}
