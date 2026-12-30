using GarmentsFloor.Api.Data;
using GarmentsFloor.Api.Services;
using GarmentsFloor.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace GarmentsFloor.Api.Tests
{
    internal sealed partial class Factory
    {
        static partial void Prepare() => Database ??= (_, demoRows, firstRows) => TestDatabase.Open(demoRows, firstRows);
    }

    internal static class TestDatabase
    {
        /// <summary>A server that tests may create and delete databases on, for example the one in docker-compose.</summary>
        private static readonly string Server = Environment.GetEnvironmentVariable("FLOOR_TEST_SQL") ?? "Server=localhost;User Id=sa;Password=Local-only-1;TrustServerCertificate=true";
        public static string Connection => new SqlConnectionStringBuilder(Server) { InitialCatalog = "floor_test" }.ConnectionString;

        public static SqlFloorDatabase Open(IReadOnlyList<IRow>? demoRows, IReadOnlyList<IRow> firstRows)
        {
            if (demoRows is null) Drop();
            return new(Connection, demoRows, firstRows);
        }

        public static void Drop()
        {
            using var context = new FloorContext(Options);
            context.Database.EnsureDeleted();
        }

        public static DbContextOptions<FloorContext> Options => new DbContextOptionsBuilder<FloorContext>().UseSqlServer(Connection).Options;
    }
}

namespace GarmentsFloor.SqlServer.Tests
{
    using GarmentsFloor.Api.Tests;

    public class SqlServerTests
    {
        private static readonly IReadOnlyList<IRow> First = [new FactorySettings { Name = "First" }];

        [Fact]
        public void The_migrations_match_the_model()
        {
            using var context = new FloorContext(TestDatabase.Options);
            Assert.False(context.Database.HasPendingModelChanges());
        }

        [Fact]
        public void A_factory_is_still_there_after_a_restart()
        {
            TestDatabase.Drop();
            using (var database = new SqlFloorDatabase(TestDatabase.Connection, null, First))
            {
                var settings = (FactorySettings)database.Load().Single();
                settings.Name = "Changed";
                database.Commit([new(Change.Update, settings)]);
            }
            using var again = new SqlFloorDatabase(TestDatabase.Connection, null, First);
            Assert.Equal("Changed", ((FactorySettings)again.Load().Single()).Name);
        }

        [Fact]
        public void A_second_server_is_turned_away()
        {
            TestDatabase.Drop();
            using var first = new SqlFloorDatabase(TestDatabase.Connection, null, First);
            Assert.Throws<InvalidOperationException>(() => new SqlFloorDatabase(TestDatabase.Connection, null, First));
        }

        [Fact]
        public async Task The_database_itself_refuses_what_must_not_happen()
        {
            await using var factory = await Factory.Open();
            void Refused(string sql, string because)
            {
                using var connection = new SqlConnection(TestDatabase.Connection);
                connection.Open();
                using var command = new SqlCommand(sql, connection);
                Assert.Contains(because, Assert.Throws<SqlException>(() => command.ExecuteNonQuery()).Message, StringComparison.Ordinal);
            }
            factory.Get<AdminService>().SaveLine(1, new(new("Line 1", ""), 0.6m));
            Refused("UPDATE AuditEntries SET [By] = 'nobody'", "never changed");
            Refused("DELETE FROM AuditEntries", "never changed");
            Refused("UPDATE TOP (1) Scans SET Good = 0, Rejected = 0", "CK_Scans_Pieces");
            Refused("UPDATE TOP (1) Scans SET ClientId = (SELECT TOP 1 ClientId FROM Scans ORDER BY Id DESC)", "ClientId");
            Refused("DELETE FROM Orders WHERE Id = 1", "REFERENCE");
            Refused("INSERT Stoppages (Id, LineId, Reason, [From]) VALUES (9999, 3, 'power', SYSDATETIMEOFFSET())", "IX_Stoppages_Open");
        }

        [Fact]
        public async Task Half_a_change_is_never_saved()
        {
            await using var factory = await Factory.Open();
            var store = factory.Get<FloorStore>();
            var before = store.Use(d => d.Audit.Count);
            // The second row points at an order that does not exist.
            Assert.Throws<DbUpdateException>(() => store.Change(c =>
            {
                c.Note("test", "x");
                c.Add(new Inspection { Id = 999, OrderId = 12345, Lot = 1, Sample = 1, Critical = 0, Major = 0, MajorAccept = 0, Minor = 0, MinorAccept = 0, Passed = true, Inspector = "", At = factory.Clock.Now });
                return 0;
            }));
            Assert.Equal(before, store.Use(d => d.Audit.Count));
        }
    }
}
