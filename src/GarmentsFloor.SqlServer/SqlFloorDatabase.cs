using System.Data;
using System.Reflection;
using GarmentsFloor.Api.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace GarmentsFloor.SqlServer;

/// <summary>
/// Saves every change in one transaction. The app answers reads from memory, so only one server may write to a
/// database: a lock held for as long as the app runs turns a second one away at the door.
/// </summary>
public sealed class SqlFloorDatabase : IFloorDatabase, IDisposable
{
    private readonly DbContextOptions<FloorContext> _options;
    private readonly SqlConnection _guard;

    public SqlFloorDatabase(string connection, IReadOnlyList<IRow>? demoRows, IReadOnlyList<IRow> firstRows)
    {
        _options = new DbContextOptionsBuilder<FloorContext>().UseSqlServer(connection, sql => sql.EnableRetryOnFailure().CommandTimeout(60)).Options;
        using (var context = new FloorContext(_options))
        {
            // The demo starts afresh each time, because its clock does.
            if (demoRows is not null) context.Database.EnsureDeleted();
            context.Database.Migrate();
        }
        _guard = new SqlConnection(new SqlConnectionStringBuilder(connection) { Pooling = false }.ConnectionString);
        _guard.Open();
        TakeLock();
        using (var context = new FloorContext(_options))
        {
            if (!context.Set<FactorySettings>().Any()) Commit([.. (demoRows ?? firstRows).Select(r => new RowChange(Change.Add, r))]);
        }
    }

    public IEnumerable<IRow> Load()
    {
        using var context = new FloorContext(_options);
        var read = typeof(SqlFloorDatabase).GetMethod(nameof(Read), BindingFlags.NonPublic | BindingFlags.Static)!;
        return [.. FloorData.LoadOrder.SelectMany(type => (IEnumerable<IRow>)read.MakeGenericMethod(type).Invoke(null, [context])!)];
    }

    public void Commit(IReadOnlyList<RowChange> changes)
    {
        using var context = new FloorContext(_options);
        context.ChangeTracker.AutoDetectChangesEnabled = false;
        foreach (var (kind, row) in changes)
        {
            context.Entry((object)row).State = kind switch { Change.Add => EntityState.Added, Change.Update => EntityState.Modified, _ => EntityState.Deleted };
        }
        // SaveChanges wraps everything in one transaction.
        context.SaveChanges();
    }

    /// <summary>Rows come back in the order they were made: a bundle's scans only make sense in that order.</summary>
    private static List<IRow> Read<T>(FloorContext context) where T : class, IRow
    {
        var key = context.Model.FindEntityType(typeof(T))!.FindPrimaryKey()!.Properties;
        var rows = context.Set<T>().AsNoTracking().OrderBy(r => EF.Property<object>(r, key[0].Name));
        return [.. (key.Count > 1 ? rows.ThenBy(r => EF.Property<object>(r, key[1].Name)) : rows).AsEnumerable().Cast<IRow>()];
    }

    private void TakeLock()
    {
        using var command = _guard.CreateCommand();
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        command.Parameters.AddWithValue("@Resource", "garments-floor");
        command.Parameters.AddWithValue("@LockMode", "Exclusive");
        command.Parameters.AddWithValue("@LockOwner", "Session");
        command.Parameters.AddWithValue("@LockTimeout", 15_000);
        var result = command.Parameters.Add("@Result", SqlDbType.Int);
        result.Direction = ParameterDirection.ReturnValue;
        command.ExecuteNonQuery();
        if ((int)result.Value! < 0) throw new InvalidOperationException("Another Garments Floor server is already using this database.");
    }

    public void Dispose() => _guard.Dispose();
}
