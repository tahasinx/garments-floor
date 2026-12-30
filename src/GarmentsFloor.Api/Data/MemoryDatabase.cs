using System.Text.Json;

namespace GarmentsFloor.Api.Data;

/// <summary>
/// Keeps rows for as long as the app runs, for the demo and for tests. It stores text, not objects, so a change
/// that somebody forgot to save goes missing here just as it would in SQL Server.
/// </summary>
public sealed class MemoryDatabase : IFloorDatabase
{
    private readonly Dictionary<Type, Dictionary<string, string>> _tables = FloorData.LoadOrder.ToDictionary(t => t, _ => new Dictionary<string, string>());

    public MemoryDatabase(IEnumerable<IRow>? rows = null) => Commit([.. (rows ?? []).Select(r => new RowChange(Change.Add, r))]);

    public IEnumerable<IRow> Load() => FloorData.LoadOrder.SelectMany(type => _tables[type].Values.Select(json => (IRow)JsonSerializer.Deserialize(json, type)!));

    public void Commit(IReadOnlyList<RowChange> changes)
    {
        foreach (var (kind, row) in changes)
        {
            var table = _tables[row.GetType()];
            if (kind == Change.Remove) { table.Remove(row.Key); continue; }
            var json = JsonSerializer.Serialize(row, row.GetType());
            if (kind == Change.Add) table.Add(row.Key, json);
            else if (table.ContainsKey(row.Key)) table[row.Key] = json;
            else throw new InvalidOperationException($"{row.GetType().Name} {row.Key} was changed before it was added.");
        }
    }
}
