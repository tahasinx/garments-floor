using GarmentsFloor.Domain.Cutting;
using GarmentsFloor.Domain.Orders;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Api.Data;

/// <summary>What factory staff type in themselves, kept in both languages.</summary>
public sealed record Text(string En, string Bn);

public enum Role { Manager, Cutting, Supervisor, Quality, Accounts }

public sealed class User
{
    public required int Id { get; init; }
    public required string Email { get; init; }
    public required Text Name { get; init; }
    public required Role Role { get; init; }
    public string PasswordHash { get; set; } = "";
}

public sealed record StyleOperation(int Sequence, Text Name, string Machine, decimal Smv, int PaisaPerDozen)
{
    public Operation ToDomain() => new(Sequence, Name.En, Machine, Smv);
}

public sealed record Style(int Id, string Code, Text Name, IReadOnlyList<StyleOperation> Operations)
{
    public decimal Smv => Operations.Sum(o => o.Smv);
    public int LastSequence => Operations.Max(o => o.Sequence);
    public StyleOperation Operation(int sequence) => Operations.First(o => o.Sequence == sequence);
}

public sealed record ColourQuantity(Text Colour, string Swatch, IReadOnlyList<SizeQuantity> Sizes)
{
    public int Pieces => Sizes.Sum(s => s.Pieces);
}

public sealed class PlannedLay
{
    public required int Id { get; init; }
    public required string Colour { get; init; }
    public required Lay Lay { get; init; }
    public DateTimeOffset? CutAt { get; set; }
}

public enum Stage { Finished, Packed }

public sealed record StageEntry(Stage Stage, int Pieces, DateTimeOffset At);

public sealed class Order
{
    public required int Id { get; init; }
    public required string Number { get; init; }
    public required string Buyer { get; init; }
    public required int StyleId { get; init; }
    public required DateOnly ShipOn { get; init; }
    public required IReadOnlyList<ColourQuantity> Colours { get; init; }
    public List<PlannedLay> Lays { get; } = [];
    public List<StageEntry> Stages { get; } = [];
    public int Pieces => Colours.Sum(c => c.Pieces);
    public int At(Stage stage) => Stages.Where(s => s.Stage == stage).Sum(s => s.Pieces);
}

public sealed class BundleTicket
{
    public required string Code { get; init; }
    public required int OrderId { get; init; }
    public required int LayId { get; init; }
    public required string Colour { get; init; }
    public required Bundle Bundle { get; init; }
    public required BundleRoute Route { get; init; }
    /// <summary>Set by the first scan. From then on the bundle belongs to that line.</summary>
    public int? LineId { get; set; }
}

public sealed class Line
{
    public required int Id { get; init; }
    public required Text Name { get; init; }
    public required int OrderId { get; set; }
    public required decimal TargetEfficiency { get; set; }
}

public sealed record Operator(int Id, string Code, Text Name, int LineId, long MonthlyWage);

public sealed class Stoppage
{
    public required int LineId { get; init; }
    public required string Reason { get; init; }
    public required DateTimeOffset From { get; init; }
    public DateTimeOffset? To { get; set; }
}

public sealed class Defect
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
}

public sealed record Inspection(int Id, int OrderId, int Lot, int Sample, int Critical, int Major, int MajorAccept, int Minor, int MinorAccept, bool Passed, string Inspector, DateTimeOffset At);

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

public sealed class FloorData
{
    public Shift Shift { get; init; } = new(new(8, 0), new(13, 0), new(14, 0), new(17, 0));
    public FactoryCalendar Calendar { get; init; } = new(DayOfWeek.Friday, new HashSet<DateOnly>());
    public List<User> Users { get; } = [];
    public List<Style> Styles { get; } = [];
    public List<Order> Orders { get; } = [];
    public Dictionary<string, BundleTicket> Bundles { get; } = [];
    public List<Line> Lines { get; } = [];
    public List<Operator> Operators { get; } = [];
    public HashSet<(int OperatorId, DateOnly Day)> Attendance { get; } = [];
    public List<Stoppage> Stoppages { get; } = [];
    public List<Defect> Defects { get; } = [];
    public List<Inspection> Inspections { get; } = [];

    public Order Order(int id) => Orders.Find(o => o.Id == id) ?? throw new NotFoundException("order");
    public Line Line(int id) => Lines.Find(l => l.Id == id) ?? throw new NotFoundException("line");
    public Style Style(int id) => Styles.Find(s => s.Id == id) ?? throw new NotFoundException("style");
    public Style StyleOf(Order order) => Style(order.StyleId);
    public BundleTicket Bundle(string code) => Bundles.GetValueOrDefault(code.Trim().ToUpperInvariant()) ?? throw new NotFoundException("bundle");
    public Operator Operator(string code) => Operators.Find(o => o.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase)) ?? throw new NotFoundException("operator");
}

public sealed class NotFoundException(string what) : Exception(what)
{
    public string What { get; } = what;
}
