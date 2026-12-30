using System.Linq.Expressions;
using System.Text.Json;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain.Cutting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GarmentsFloor.SqlServer;

/// <summary>
/// One table for each kind of row. Keys are given out by the app, and the database checks what must never
/// happen: a missing parent, a second bundle with the same code, the same scan saved twice.
/// </summary>
public sealed class FloorContext(DbContextOptions<FloorContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<decimal>().HavePrecision(9, 4);
        configurationBuilder.Properties<string>().HaveMaxLength(200);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        Table<FactorySettings>(modelBuilder, "FactorySettings", x => x.Id, e =>
        {
            e.Ignore(x => x.Shift).Ignore(x => x.Calendar);
            Json(e.Property(x => x.Holidays));
        });
        Table<User>(modelBuilder, "Users", x => x.Id, e =>
        {
            Name(e, x => x.Name);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.PasswordHash).HasMaxLength(500);
        });
        Table<Style>(modelBuilder, "Styles", x => x.Id, e =>
        {
            Name(e, x => x.Name);
            Json(e.Property(x => x.Operations));
            e.Ignore(x => x.Smv).Ignore(x => x.LastSequence);
            e.HasIndex(x => x.Code).IsUnique();
        });
        Table<Order>(modelBuilder, "Orders", x => x.Id, e =>
        {
            Json(e.Property(x => x.Colours));
            e.Ignore(x => x.Lays).Ignore(x => x.Stages).Ignore(x => x.Pieces);
            e.HasIndex(x => x.Number).IsUnique();
            Parent<Order, Style>(e, x => x.StyleId);
        });
        Table<PlannedLay>(modelBuilder, "Lays", x => x.Id, e =>
        {
            Json(e.Property(x => x.Marker));
            e.Ignore(x => x.Lay);
            Parent<PlannedLay, Order>(e, x => x.OrderId);
        });
        Table<StageEntry>(modelBuilder, "StageEntries", x => x.Id, e =>
        {
            Parent<StageEntry, Order>(e, x => x.OrderId);
            e.ToTable(t => t.HasCheckConstraint("CK_StageEntries_Pieces", "[Pieces] > 0"));
        });
        Table<Line>(modelBuilder, "Lines", x => x.Id, e =>
        {
            Name(e, x => x.Name);
            Parent<Line, Order>(e, x => x.OrderId);
        });
        Table<Operator>(modelBuilder, "Operators", x => x.Id, e =>
        {
            Name(e, x => x.Name);
            Json(e.Property(x => x.Machines));
            e.HasIndex(x => x.Code).IsUnique();
            Parent<Operator, Line>(e, x => x.LineId);
        });
        Table<Attendance>(modelBuilder, "Attendance", x => new { x.OperatorId, x.Day }, e => Parent<Attendance, Operator>(e, x => x.OperatorId));
        Table<BundleTicket>(modelBuilder, "Bundles", x => x.Code, e =>
        {
            e.Property(x => x.Code).HasMaxLength(20);
            e.Ignore(x => x.Bundle).Ignore(x => x.Route);
            Parent<BundleTicket, Order>(e, x => x.OrderId);
            Parent<BundleTicket, PlannedLay>(e, x => x.LayId);
            Parent<BundleTicket, Line>(e, x => x.LineId);
        });
        Table<ScanRow>(modelBuilder, "Scans", x => x.Id, e =>
        {
            e.Property(x => x.BundleCode).HasMaxLength(20);
            // The last word on scans that arrive twice.
            e.HasIndex(x => x.ClientId).IsUnique();
            e.HasIndex(x => x.At);
            Parent<ScanRow, BundleTicket>(e, x => x.BundleCode);
            Parent<ScanRow, Operator>(e, x => x.OperatorId);
            e.ToTable(t => t.HasCheckConstraint("CK_Scans_Pieces", "[Good] >= 0 AND [Rejected] >= 0 AND [Good] + [Rejected] > 0"));
        });
        Table<Machine>(modelBuilder, "Machines", x => x.Id, e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            Parent<Machine, Line>(e, x => x.LineId);
        });
        Table<Stoppage>(modelBuilder, "Stoppages", x => x.Id, e =>
        {
            Parent<Stoppage, Line>(e, x => x.LineId);
            Parent<Stoppage, Machine>(e, x => x.MachineId);
            // A line can only be standing still once.
            e.HasIndex(x => x.LineId, "IX_Stoppages_Open").IsUnique().HasFilter("[To] IS NULL");
        });
        Table<Defect>(modelBuilder, "Defects", x => x.Id, e =>
        {
            e.Property(x => x.BundleCode).HasMaxLength(20);
            Parent<Defect, BundleTicket>(e, x => x.BundleCode);
            Parent<Defect, Order>(e, x => x.OrderId);
            Parent<Defect, Line>(e, x => x.LineId);
            Parent<Defect, Operator>(e, x => x.OperatorId);
        });
        Table<Inspection>(modelBuilder, "Inspections", x => x.Id, e => Parent<Inspection, Order>(e, x => x.OrderId));
        Table<LineJob>(modelBuilder, "LineJobs", x => x.Id, e =>
        {
            Parent<LineJob, Line>(e, x => x.LineId);
            Parent<LineJob, Order>(e, x => x.OrderId);
        });
        Table<ServiceRecord>(modelBuilder, "ServiceRecords", x => x.Id, e =>
        {
            e.Property(x => x.Note).HasMaxLength(300);
            Parent<ServiceRecord, Machine>(e, x => x.MachineId);
        });
        Table<AlertRule>(modelBuilder, "AlertRules", x => x.Kind, e => e.Property(x => x.Kind).HasMaxLength(30));
        Table<Alert>(modelBuilder, "Alerts", x => x.Id, e =>
        {
            Name(e, x => x.Name);
            e.Property(x => x.Kind).HasMaxLength(30);
            e.HasIndex(x => new { x.Kind, x.Subject }, "IX_Alerts_Open").IsUnique().HasFilter("[EndedAt] IS NULL");
        });
        Table<AuditEntry>(modelBuilder, "AuditEntries", x => x.Id, e =>
        {
            e.Property(x => x.Action).HasMaxLength(50);
            Json(e.Property(x => x.Values));
            e.ToTable(t => t.HasTrigger("AuditEntries_NeverChange"));
        });
    }

    private static void Table<T>(ModelBuilder model, string name, Expression<Func<T, object?>> key, Action<EntityTypeBuilder<T>> more) where T : class
    {
        var entity = model.Entity<T>();
        entity.ToTable(name).HasKey(key);
        foreach (var part in entity.Metadata.FindPrimaryKey()!.Properties) part.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
        more(entity);
    }

    /// <summary>Nothing disappears because its parent does.</summary>
    private static void Parent<T, TParent>(EntityTypeBuilder<T> entity, Expression<Func<T, object?>> key) where T : class where TParent : class =>
        entity.HasOne<TParent>().WithMany().HasForeignKey(key).OnDelete(DeleteBehavior.Restrict);

    private static void Name<T>(EntityTypeBuilder<T> entity, Expression<Func<T, Text?>> name) where T : class =>
        entity.ComplexProperty(name, p =>
        {
            p.IsRequired();
            p.Property(t => t!.En).HasColumnName("NameEn");
            p.Property(t => t!.Bn).HasColumnName("NameBn");
        });

    /// <summary>Lists that are only ever read and written whole, such as the sizes of a colour, stay in one column.</summary>
    private static void Json<T>(PropertyBuilder<IReadOnlyList<T>> property) => property.HasColumnType("nvarchar(max)").HasMaxLength(-1).HasConversion(
        list => JsonSerializer.Serialize(list, JsonSerializerOptions.Default),
        text => JsonSerializer.Deserialize<List<T>>(text, JsonSerializerOptions.Default)!,
        new ValueComparer<IReadOnlyList<T>>((a, b) => ReferenceEquals(a, b), list => list.Count, list => list));
}

/// <summary>Lets "dotnet ef migrations add" run without a server.</summary>
public sealed class FloorContextFactory : IDesignTimeDbContextFactory<FloorContext>
{
    public FloorContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<FloorContext>().UseSqlServer("Server=design-time-only").Options);
}
