using GarmentsFloor.Domain.Orders;

namespace GarmentsFloor.Api.Data;

/// <summary>The whole factory, loaded once and kept in step with the database by <see cref="FloorStore"/>.</summary>
public sealed class FloorData
{
    public FactorySettings Settings { get; private set; } = new();
    public Shift Shift => Settings.Shift;
    public FactoryCalendar Calendar => Settings.Calendar;
    public List<User> Users { get; } = [];
    public List<Style> Styles { get; } = [];
    public List<Order> Orders { get; } = [];
    public Dictionary<string, BundleTicket> Bundles { get; } = [];
    public List<ScanRow> Scans { get; } = [];
    public HashSet<Guid> ScanIds { get; } = [];
    public List<Line> Lines { get; } = [];
    public List<Operator> Operators { get; } = [];
    public HashSet<(int OperatorId, DateOnly Day)> Attendance { get; } = [];
    public List<Stoppage> Stoppages { get; } = [];
    public List<Defect> Defects { get; } = [];
    public List<Inspection> Inspections { get; } = [];
    public List<LineJob> Jobs { get; } = [];
    public List<Machine> Machines { get; } = [];
    public List<ServiceRecord> Services { get; } = [];
    public List<AlertRule> Rules { get; } = [];
    public List<Alert> Alerts { get; } = [];
    public List<AuditEntry> Audit { get; } = [];

    public Order Order(int id) => Orders.Find(o => o.Id == id) ?? throw new NotFoundException("order");
    public Line Line(int id) => Lines.Find(l => l.Id == id) ?? throw new NotFoundException("line");
    public Style Style(int id) => Styles.Find(s => s.Id == id) ?? throw new NotFoundException("style");
    public Style StyleOf(Order order) => Style(order.StyleId);
    public Machine Machine(int id) => Machines.Find(m => m.Id == id) ?? throw new NotFoundException("machine");
    public BundleTicket Bundle(string? code) => Bundles.GetValueOrDefault((code ?? "").Trim().ToUpperInvariant()) ?? throw new NotFoundException("bundle");
    public Operator Operator(int id) => Operators.Find(o => o.Id == id) ?? throw new NotFoundException("operator");
    public Operator Operator(string? code) => Operators.Find(o => o.Active && o.Code.Equals((code ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? throw new NotFoundException("operator");
    public IEnumerable<Operator> Crew(int lineId) => Operators.Where(o => o.LineId == lineId && o.Active);

    /// <summary>Puts a row where it belongs. Loading a factory and changing it go through this same door.</summary>
    public void Add(IRow row)
    {
        switch (row)
        {
            case FactorySettings x: Settings = x; break;
            case User x: Users.Add(x); break;
            case Style x: Styles.Add(x); break;
            case Order x: Orders.Add(x); break;
            case PlannedLay x: Order(x.OrderId).Lays.Add(x); break;
            case StageEntry x: Order(x.OrderId).Stages.Add(x); break;
            case BundleTicket x: x.Route = new(x.Bundle.Pieces, StyleOf(Order(x.OrderId)).Operations.Select(o => o.Sequence)); Bundles.Add(x.Code, x); break;
            case ScanRow x: Bundles[x.BundleCode].Route.Record(x.Sequence, x.OperatorId, x.Good, x.Rejected, x.At); Scans.Add(x); ScanIds.Add(x.ClientId); break;
            case Line x: Lines.Add(x); break;
            case Operator x: Operators.Add(x); break;
            case Attendance x: Attendance.Add((x.OperatorId, x.Day)); break;
            case Stoppage x: Stoppages.Add(x); break;
            case Defect x: Defects.Add(x); break;
            case Inspection x: Inspections.Add(x); break;
            case LineJob x: Jobs.Add(x); break;
            case Machine x: Machines.Add(x); break;
            case ServiceRecord x: Services.Add(x); break;
            case AlertRule x: Rules.Add(x); break;
            case Alert x: Alerts.Add(x); break;
            case AuditEntry x: Audit.Add(x); break;
            default: throw new ArgumentException($"No place for {row.GetType().Name}.", nameof(row));
        }
    }

    public void Remove(IRow row)
    {
        switch (row)
        {
            case PlannedLay x: Order(x.OrderId).Lays.Remove(x); break;
            case Attendance x: Attendance.Remove((x.OperatorId, x.Day)); break;
            case LineJob x: Jobs.Remove(x); break;
            default: throw new ArgumentException($"{row.GetType().Name} is never removed.", nameof(row));
        }
    }

    /// <summary>The order rows must be loaded in: a row may only point at rows of an earlier type.</summary>
    public static readonly Type[] LoadOrder =
    [
        typeof(FactorySettings), typeof(User), typeof(Style), typeof(Order), typeof(PlannedLay), typeof(StageEntry), typeof(Line), typeof(Operator), typeof(Attendance),
        typeof(BundleTicket), typeof(ScanRow), typeof(Machine), typeof(Stoppage), typeof(Defect), typeof(Inspection), typeof(LineJob), typeof(ServiceRecord), typeof(AlertRule), typeof(Alert), typeof(AuditEntry),
    ];
}
