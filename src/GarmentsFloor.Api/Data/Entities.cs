using System.Text.Json.Serialization;
using GarmentsFloor.Domain.Cutting;
using GarmentsFloor.Domain.Orders;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Api.Data;

/// <summary>What factory staff type in themselves, kept in both languages.</summary>
public sealed record Text(string En, string Bn);

public enum Role { Manager, Cutting, Supervisor, Quality, Accounts, Buyer }

/// <summary>One row of one table. The key is unique within its type.</summary>
public interface IRow { string Key { get; } }

public sealed class User : IRow
{
    public required int Id { get; init; }
    public required string Email { get; init; }
    public required Text Name { get; set; }
    public required Role Role { get; set; }
    /// <summary>Which buyer's orders this person sees. Only set for the role Buyer.</summary>
    public string? Buyer { get; set; }
    public bool Active { get; set; } = true;
    public string PasswordHash { get; set; } = "";
    /// <summary>Changes with the password and the role, which signs out every session opened before.</summary>
    public Guid Stamp { get; set; } = Guid.NewGuid();
    string IRow.Key => $"{Id}";
}

public sealed record StyleOperation(int Sequence, Text Name, string Machine, decimal Smv, int PaisaPerDozen)
{
    public Operation ToDomain() => new(Sequence, Name.En, Machine, Smv);
}

public sealed class Style : IRow
{
    public required int Id { get; init; }
    public required string Code { get; set; }
    public required Text Name { get; set; }
    public required IReadOnlyList<StyleOperation> Operations { get; set; }
    public decimal Smv => Operations.Sum(o => o.Smv);
    [JsonIgnore] public int LastSequence => Operations.Max(o => o.Sequence);
    public StyleOperation Operation(int sequence) => Operations.First(o => o.Sequence == sequence);
    string IRow.Key => $"{Id}";
}

public sealed record ColourQuantity(Text Colour, string Swatch, IReadOnlyList<SizeQuantity> Sizes)
{
    public int Pieces => Sizes.Sum(s => s.Pieces);
}

public sealed class PlannedLay : IRow
{
    public required int Id { get; init; }
    public required int OrderId { get; init; }
    public required string Colour { get; init; }
    public required int Number { get; init; }
    public required int Plies { get; init; }
    public required IReadOnlyList<SizeQuantity> Marker { get; init; }
    public DateTimeOffset? CutAt { get; set; }
    [JsonIgnore] public Lay Lay => new(Number, Plies, Marker);
    string IRow.Key => $"{Id}";
}

public enum Stage { Finished, Packed }

public sealed class StageEntry : IRow
{
    public required int Id { get; init; }
    public required int OrderId { get; init; }
    public required Stage Stage { get; init; }
    public required int Pieces { get; init; }
    public required DateTimeOffset At { get; init; }
    string IRow.Key => $"{Id}";
}

public sealed class Order : IRow
{
    public required int Id { get; init; }
    public required string Number { get; init; }
    public required string Buyer { get; init; }
    public required int StyleId { get; init; }
    public required DateOnly ShipOn { get; set; }
    public required IReadOnlyList<ColourQuantity> Colours { get; init; }
    [JsonIgnore] public List<PlannedLay> Lays { get; } = [];
    [JsonIgnore] public List<StageEntry> Stages { get; } = [];
    [JsonIgnore] public int Pieces => Colours.Sum(c => c.Pieces);
    public int At(Stage stage) => Stages.Where(s => s.Stage == stage).Sum(s => s.Pieces);
    string IRow.Key => $"{Id}";
}

public sealed class BundleTicket : IRow
{
    public required string Code { get; init; }
    public required int OrderId { get; init; }
    public required int LayId { get; init; }
    public required string Colour { get; init; }
    public required int Number { get; init; }
    public required string Size { get; init; }
    public required string Shade { get; init; }
    public required string RollNumber { get; init; }
    public required int FirstPly { get; init; }
    public required int LastPly { get; init; }
    /// <summary>Set by the first scan. From then on the bundle belongs to that line.</summary>
    public int? LineId { get; set; }
    [JsonIgnore] public Bundle Bundle => new(Number, Size, Shade, RollNumber, FirstPly, LastPly);
    /// <summary>Rebuilt from the scans when the factory is loaded.</summary>
    [JsonIgnore] public BundleRoute Route { get; set; } = null!;
    string IRow.Key => Code;
}

/// <summary>One scan as it was saved. ClientId is made by the phone, so sending a scan twice cannot count it twice.</summary>
public sealed class ScanRow : IRow
{
    public required long Id { get; init; }
    public required Guid ClientId { get; init; }
    public required string BundleCode { get; init; }
    public required int Sequence { get; init; }
    public required int OperatorId { get; init; }
    public required int Good { get; init; }
    public required int Rejected { get; init; }
    public required DateTimeOffset At { get; init; }
    public required string SavedBy { get; init; }
    string IRow.Key => $"{Id}";
}

public sealed class Line : IRow
{
    public required int Id { get; init; }
    public required Text Name { get; set; }
    /// <summary>What is being sewn now. Null on a line that has nothing to do.</summary>
    public int? OrderId { get; set; }
    public required decimal TargetEfficiency { get; set; }
    string IRow.Key => $"{Id}";
}

public sealed class Operator : IRow
{
    public required int Id { get; init; }
    public required string Code { get; init; }
    public required Text Name { get; set; }
    public required int LineId { get; set; }
    public required long MonthlyWage { get; set; }
    /// <summary>Machines this person was trained on, besides those they have already worked at.</summary>
    public IReadOnlyList<string> Machines { get; set; } = [];
    /// <summary>The step they are seated at, once a supervisor has accepted a new seating.</summary>
    public int? Seat { get; set; }
    public bool Active { get; set; } = true;
    string IRow.Key => $"{Id}";
}

public sealed class Attendance : IRow
{
    public required int OperatorId { get; init; }
    public required DateOnly Day { get; init; }
    string IRow.Key => $"{OperatorId}/{Day:yyyy-MM-dd}";
}

public sealed class Stoppage : IRow
{
    public required int Id { get; init; }
    public required int LineId { get; init; }
    public required string Reason { get; init; }
    public int? MachineId { get; init; }
    public required DateTimeOffset From { get; init; }
    public DateTimeOffset? To { get; set; }
    string IRow.Key => $"{Id}";
}

public sealed class Defect : IRow
{
    public required int Id { get; init; }
    public required string BundleCode { get; init; }
    public required int OrderId { get; init; }
    public required int LineId { get; init; }
    public required int Sequence { get; init; }
    public required int OperatorId { get; init; }
    public required string Type { get; init; }
    public required int Pieces { get; init; }
    public required DateTimeOffset At { get; init; }
    public DateTimeOffset? ReworkedAt { get; set; }
    string IRow.Key => $"{Id}";
}

public sealed class Inspection : IRow
{
    public required int Id { get; init; }
    public required int OrderId { get; init; }
    public required int Lot { get; init; }
    public required int Sample { get; init; }
    public required int Critical { get; init; }
    public required int Major { get; init; }
    public required int MajorAccept { get; init; }
    public required int Minor { get; init; }
    public required int MinorAccept { get; init; }
    public required bool Passed { get; init; }
    public required string Inspector { get; init; }
    public required DateTimeOffset At { get; init; }
    string IRow.Key => $"{Id}";
}

/// <summary>Pieces of an order given to a line. The position is its place in that line's queue.</summary>
public sealed class LineJob : IRow
{
    public required int Id { get; init; }
    public required int LineId { get; init; }
    public required int OrderId { get; init; }
    public required int Pieces { get; init; }
    public required int Position { get; init; }
    string IRow.Key => $"{Id}";
}

public sealed class Machine : IRow
{
    public required int Id { get; init; }
    public required string Code { get; init; }
    public required string Kind { get; set; }
    public required int LineId { get; set; }
    public required int ServiceEveryDays { get; set; }
    public required DateOnly LastService { get; set; }
    public bool Active { get; set; } = true;
    string IRow.Key => $"{Id}";
}

public sealed class ServiceRecord : IRow
{
    public required int Id { get; init; }
    public required int MachineId { get; init; }
    public required DateOnly Day { get; init; }
    public required string Note { get; init; }
    public required string By { get; init; }
    string IRow.Key => $"{Id}";
}

public sealed class AlertRule : IRow
{
    public required string Kind { get; init; }
    public required int Limit { get; set; }
    /// <summary>Minutes nobody may ignore it before the manager is called in.</summary>
    public required int EscalateAfter { get; set; }
    public bool Enabled { get; set; } = true;
    string IRow.Key => Kind;
}

public sealed class Alert : IRow
{
    public required int Id { get; init; }
    public required string Kind { get; init; }
    /// <summary>What it is about, such as line 2. The same trouble never raises two open alerts.</summary>
    public required string Subject { get; init; }
    public required Role For { get; init; }
    public required string Path { get; init; }
    public required Text Name { get; init; }
    public required int Value { get; set; }
    public required DateTimeOffset At { get; init; }
    public string? SeenBy { get; set; }
    public DateTimeOffset? SeenAt { get; set; }
    public DateTimeOffset? EscalatedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    string IRow.Key => $"{Id}";
}

/// <summary>Who did what, and when. Rows are added and never changed.</summary>
public sealed class AuditEntry : IRow
{
    public required long Id { get; init; }
    public required DateTimeOffset At { get; init; }
    public required string By { get; init; }
    public required string Action { get; init; }
    public required string Subject { get; init; }
    public required IReadOnlyList<string> Values { get; init; }
    string IRow.Key => $"{Id}";
}

/// <summary>The factory's own settings. There is exactly one.</summary>
public sealed class FactorySettings : IRow
{
    public int Id { get; init; } = 1;
    public string Name { get; set; } = "";
    public TimeOnly Start { get; set; } = new(8, 0);
    public TimeOnly BreakFrom { get; set; } = new(13, 0);
    public TimeOnly BreakTo { get; set; } = new(14, 0);
    public TimeOnly End { get; set; } = new(17, 0);
    public DayOfWeek WeeklyHoliday { get; set; } = DayOfWeek.Friday;
    public IReadOnlyList<DateOnly> Holidays { get; set; } = [];
    [JsonIgnore] public Shift Shift => new(Start, BreakFrom, BreakTo, End);
    [JsonIgnore] public FactoryCalendar Calendar => new(WeeklyHoliday, Holidays.ToHashSet());
    string IRow.Key => "1";
}

public sealed record Shift(TimeOnly Start, TimeOnly BreakFrom, TimeOnly BreakTo, TimeOnly End)
{
    public int Minutes => (int)((End - Start) - (BreakTo - BreakFrom)).TotalMinutes;

    /// <summary>Working minutes between the start of the shift and this moment, with the meal break left out.</summary>
    public decimal WorkedBy(TimeOnly at)
    {
        if (at <= Start) return 0;
        var end = at > End ? End : at;
        var pause = end <= BreakFrom ? TimeSpan.Zero : (end < BreakTo ? end : BreakTo) - BreakFrom;
        return (decimal)(end - Start - pause).TotalMinutes;
    }

    /// <summary>The opposite of <see cref="WorkedBy"/>: the clock time after this many working minutes.</summary>
    public TimeOnly After(double minutes)
    {
        var at = Start.AddMinutes(minutes);
        return at < BreakFrom ? at : at.Add(BreakTo - BreakFrom);
    }
}

public sealed class NotFoundException(string what) : Exception(what)
{
    public string What { get; } = what;
}
