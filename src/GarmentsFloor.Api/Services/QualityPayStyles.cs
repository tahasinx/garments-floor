using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Pay;
using GarmentsFloor.Domain.Quality;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Api.Services;

public sealed record DefectInput(string BundleCode, int Sequence, string Type, int Pieces);
public sealed record DefectView(int Id, string BundleCode, Text Line, Text Operation, Text Operator, string Type, int Pieces, DateTimeOffset At, DateTimeOffset? ReworkedAt);
public sealed record Count(string Key, int Pieces);
public sealed record PersonDefects(Text Name, string Code, Text Line, int Defects, int Sewn, decimal PerHundred);
public sealed record QualityView(int Days, int Sewn, int Defects, decimal PerHundred, IReadOnlyList<Count> ByType, IReadOnlyList<PersonDefects> ByOperator, IReadOnlyList<DefectView> Open, IReadOnlyList<InspectionView> Inspections);
public sealed record InspectionView(int Id, string OrderNumber, int Lot, int Sample, int Critical, int Major, int MajorAccept, int Minor, int MinorAccept, bool Passed, string Inspector, DateTimeOffset At);
public sealed record InspectionPlan(int Lot, int Sample, int MajorAccept, int MinorAccept);
public sealed record InspectionInput(int OrderId, int Lot, int Critical, int Major, int Minor);

public sealed class QualityService(FloorStore store, IFloorClock clock)
{
    public static readonly string[] Types = ["brokenStitch", "skippedStitch", "openSeam", "unevenHem", "puckering", "stain", "shade", "label"];
    private const decimal MajorAql = 2.5m, MinorAql = 4.0m;

    public QualityView Summary(int days) => store.Use(d =>
    {
        days = Math.Clamp(days, 1, 60);
        var from = clock.Now.Day().AddDays(1 - days);
        var defects = d.Defects.Where(x => x.At.Day() >= from).ToList();
        var last = d.Orders.ToDictionary(o => o.Id, o => d.StyleOf(o).LastSequence);
        var scans = d.Bundles.Values.SelectMany(b => b.Route.Scans.Select(s => (Scan: s, Final: s.Sequence == last[b.OrderId]))).Where(s => s.Scan.At.Day() >= from).ToList();
        var sewn = scans.Where(s => s.Final).Sum(s => s.Scan.Good);
        var byPerson = scans.GroupBy(s => s.Scan.OperatorId).ToDictionary(g => g.Key, g => g.Sum(s => s.Scan.Good));
        var total = defects.Sum(x => x.Pieces);
        return new QualityView(days, sewn, total, PerHundred(total, sewn),
            [.. defects.GroupBy(x => x.Type).Select(g => new Count(g.Key, g.Sum(x => x.Pieces))).OrderByDescending(c => c.Pieces)],
            [.. defects.GroupBy(x => x.OperatorId).Select(g =>
            {
                var person = d.Operators.First(o => o.Id == g.Key);
                var made = byPerson.GetValueOrDefault(g.Key);
                return new PersonDefects(person.Name, person.Code, d.Line(person.LineId).Name, g.Sum(x => x.Pieces), made, PerHundred(g.Sum(x => x.Pieces), made));
            }).OrderByDescending(p => p.PerHundred).Take(8)],
            [.. d.Defects.Where(x => x.ReworkedAt is null).OrderByDescending(x => x.At).Select(x => View(d, x))],
            [.. d.Inspections.OrderByDescending(i => i.At).Select(i => new InspectionView(i.Id, d.Order(i.OrderId).Number, i.Lot, i.Sample, i.Critical, i.Major, i.MajorAccept, i.Minor, i.MinorAccept, i.Passed, i.Inspector, i.At))]);
    });

    /// <summary>Whoever sewed that step on that bundle is found from the scans; the inspector never has to name anyone.</summary>
    public DefectView Record(DefectInput input) => store.Change(c =>
    {
        var d = c.Data;
        var bundle = d.Bundle(input.BundleCode);
        if (!Types.Contains(input.Type)) throw new RuleException("defect.type");
        var scan = bundle.Route.Scans.LastOrDefault(s => s.Sequence == input.Sequence && s.Good > 0) ?? throw new RuleException("defect.notSewn");
        var sewn = bundle.Route.Scans.Where(s => s.Sequence == input.Sequence).Sum(s => s.Good);
        if (input.Pieces < 1 || input.Pieces > sewn) throw new RuleException("defect.quantity", sewn);
        var defect = new Defect
        {
            Id = SewingService.Next(d.Defects, x => x.Id), BundleCode = bundle.Code, OrderId = bundle.OrderId, LineId = bundle.LineId!.Value, Sequence = input.Sequence,
            OperatorId = scan.OperatorId, Type = input.Type, Pieces = input.Pieces, At = clock.Now,
        };
        c.Add(defect);
        c.Note("quality.fault", bundle.Code, input.Type, input.Pieces);
        return View(d, defect);
    });

    public DefectView Rework(int id) => store.Change(c =>
    {
        var d = c.Data;
        var defect = d.Defects.Find(x => x.Id == id) ?? throw new NotFoundException("defect");
        if (defect.ReworkedAt is not null) throw new RuleException("defect.done");
        defect.ReworkedAt = clock.Now;
        c.Update(defect);
        c.Note("quality.repair", defect.BundleCode, defect.Type, defect.Pieces);
        return View(d, defect);
    });

    public static InspectionPlan PlanFor(int lot)
    {
        var major = Aql.PlanFor(lot, MajorAql);
        var minor = Aql.PlanFor(lot, MinorAql);
        // Both kinds are counted on the same garments, so the larger sample is drawn. That can only be stricter.
        return new(lot, Math.Max(major.SampleSize, minor.SampleSize), major.Accept, minor.Accept);
    }

    public InspectionView Inspect(InspectionInput input) => store.Change(c =>
    {
        var d = c.Data;
        var order = d.Order(input.OrderId);
        var free = order.At(Stage.Packed) - d.Inspections.Where(i => i.OrderId == order.Id && i.Passed).Sum(i => i.Lot);
        if (input.Lot > free) throw new RuleException("inspection.lot", free);
        var plan = PlanFor(input.Lot);
        if (input.Critical < 0 || input.Major < 0 || input.Minor < 0) throw new RuleException("inspection.counts");
        var passed = input.Critical == 0 && input.Major <= plan.MajorAccept && input.Minor <= plan.MinorAccept;
        var i = c.Add(new Inspection
        {
            Id = SewingService.Next(d.Inspections, x => x.Id), OrderId = order.Id, Lot = input.Lot, Sample = plan.Sample, Critical = input.Critical, Major = input.Major, MajorAccept = plan.MajorAccept,
            Minor = input.Minor, MinorAccept = plan.MinorAccept, Passed = passed, Inspector = c.By, At = clock.Now,
        });
        c.Note(passed ? "quality.pass" : "quality.fail", order.Number, input.Lot);
        return new InspectionView(i.Id, order.Number, i.Lot, i.Sample, i.Critical, i.Major, i.MajorAccept, i.Minor, i.MinorAccept, i.Passed, i.Inspector, i.At);
    });

    private static decimal PerHundred(int defects, int sewn) => sewn == 0 ? 0 : Math.Round(defects * 100m / sewn, 1);

    private static DefectView View(FloorData d, Defect x) => new(x.Id, x.BundleCode, d.Line(x.LineId).Name, d.StyleOf(d.Order(x.OrderId)).Operation(x.Sequence).Name,
        d.Operators.First(o => o.Id == x.OperatorId).Name, x.Type, x.Pieces, x.At, x.ReworkedAt);
}

public sealed record PayWork(Text Operation, string Style, int Pieces, int PaisaPerDozen);
public sealed record PayRow(int OperatorId, string Code, Text Name, Text Line, int Days, int Pieces, long Earned, long Guaranteed, long TopUp, long Total, IReadOnlyList<PayWork> Work);
public sealed record PayView(int Year, int Month, int Workdays, long Total, long TopUp, IReadOnlyList<PayRow> Rows);

public sealed class PayService(FloorStore store)
{
    public PayView Month(int year, int month) => store.Use(d =>
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12) throw new RuleException("pay.month");
        var days = Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(n => new DateOnly(year, month, n)).ToList();
        var workdays = days.Count(d.Calendar.IsWorkday);
        var styles = d.Orders.ToDictionary(o => o.Id, d.StyleOf);
        var work = d.Bundles.Values.SelectMany(b => b.Route.Scans.Select(s => (s.OperatorId, Day: s.At.Day(), s.Good, Style: styles[b.OrderId], s.Sequence)))
            .Where(s => s.Day.Year == year && s.Day.Month == month).ToLookup(s => s.OperatorId);
        var rows = d.Operators.Where(o => o.Active || work.Contains(o.Id)).Select(o =>
        {
            var lines = work[o.Id].GroupBy(s => (s.Style, s.Sequence)).Select(g => (g.Key.Style, Op: g.Key.Style.Operation(g.Key.Sequence), Pieces: g.Sum(s => s.Good))).ToList();
            // A day worked on a holiday still earns by the piece, but the guarantee covers no more than the month.
            var attended = Math.Min(workdays, days.Count(day => d.Attendance.Contains((o.Id, day))));
            var pay = PieceRatePay.Calculate(lines.Select(l => new PieceWork(l.Op.Name.En, l.Pieces, l.Op.PaisaPerDozen)), o.MonthlyWage, attended, workdays);
            return new PayRow(o.Id, o.Code, o.Name, d.Line(o.LineId).Name, attended, lines.Sum(l => l.Pieces), pay.Earned, pay.Guaranteed, pay.TopUp, pay.Total,
                [.. lines.Select(l => new PayWork(l.Op.Name, l.Style.Code, l.Pieces, l.Op.PaisaPerDozen))]);
        }).ToList();
        return new PayView(year, month, workdays, rows.Sum(r => r.Total), rows.Sum(r => r.TopUp), rows);
    });
}

public sealed record StationView(IReadOnlyList<Text> Operations, string Machine, decimal Smv, int Operators, decimal PiecesPerHour, bool Bottleneck);
public sealed record BalanceView(int Operators, decimal Smv, decimal PiecesPerHour, decimal Efficiency, IReadOnlyList<StationView> Stations);

public sealed class StyleService(FloorStore store)
{
    public IReadOnlyList<Style> List() => store.Use(d => d.Styles.ToList());

    public BalanceView Balance(int id, int operators) => store.Use(d =>
    {
        if (operators > 200) throw new RuleException("line.tooMany");
        var style = d.Style(id);
        var plan = LineBalancer.Balance([.. style.Operations.Select(o => o.ToDomain())], operators);
        return new BalanceView(plan.Operators, plan.Smv, plan.PiecesPerHour, plan.BalanceEfficiency,
            [.. plan.Stations.Select(s => new StationView([.. s.Operations.Select(o => style.Operation(o.Sequence).Name)], s.Operations[0].Machine, s.Smv, s.Operators, 60 / s.Cycle, s == plan.Bottleneck))]);
    });
}
