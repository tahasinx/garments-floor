using System.Globalization;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Api.Services;

public sealed record LineView(
    int Id, Text Name, string OrderNumber, string Buyer, Text Style, int Operators, int Present, decimal Smv,
    int Made, int TargetNow, int TargetDay, decimal Efficiency, decimal EfficiencyRunning, decimal TargetEfficiency,
    int StoppedMinutes, StopView? Stopped, IReadOnlyList<HourView> Hours, IReadOnlyList<StepView> Steps);
public sealed record StopView(string Reason, DateTimeOffset From);
public sealed record HourView(string From, int Made, int Target, bool Current);
public sealed record StepView(int Sequence, Text Name, string Machine, int Waiting, int Done, bool Slowest);
public sealed record FloorView(DateTimeOffset Now, bool ShiftOver, IReadOnlyList<LineView> Lines);
public sealed record PersonView(int Id, string Code, Text Name, bool Present, int Pieces);
public sealed record StoppageView(string Reason, DateTimeOffset From, DateTimeOffset? To, int Minutes);
public sealed record LineDetail(LineView Line, decimal? BalancedPerHour, IReadOnlyList<PersonView> People, IReadOnlyList<StoppageView> Stoppages);

public sealed record BundleStep(int Sequence, Text Name, string Machine, int Waiting, int Good, int Rejected, IReadOnlyList<Text> By);
public sealed record BundleView(string Code, string OrderNumber, Text Style, Text Colour, string Swatch, string Size, string Shade, string Roll, int Pieces, Text? Line, bool Complete, int? Next, IReadOnlyList<BundleStep> Steps);
public sealed record ScanInput(string OperatorCode, int Sequence, int Good, int Rejected);

public sealed class SewingService(FloorStore store, IFloorClock clock)
{
    public static readonly string[] StopReasons = ["machine", "material", "power", "quality", "changeover", "absence"];

    public FloorView Floor() => store.Use(d =>
    {
        var now = clock.Now;
        return new FloorView(now, now.Time() >= d.Shift.End, [.. d.Lines.Select(l => View(d, l, now))]);
    });

    public LineDetail Line(int id) => store.Use(d =>
    {
        var now = clock.Now;
        var line = d.Line(id);
        var view = View(d, line, now);
        var pieces = d.Bundles.Values.Where(b => b.LineId == id).SelectMany(b => b.Route.Scans)
            .Where(s => s.At.Day() == now.Day()).GroupBy(s => s.OperatorId).ToDictionary(g => g.Key, g => g.Sum(s => s.Good));
        return new LineDetail(view, Balanced(d.StyleOf(d.Order(line.OrderId)), view.Present),
            [.. d.Operators.Where(o => o.LineId == id).Select(o => new PersonView(o.Id, o.Code, o.Name, d.Attendance.Contains((o.Id, now.Day())), pieces.GetValueOrDefault(o.Id)))],
            [.. d.Stoppages.Where(s => s.LineId == id && s.From.Day() == now.Day()).OrderByDescending(s => s.From)
                .Select(s => new StoppageView(s.Reason, s.From, s.To, (int)Minutes(d, s, now)))]);
    });

    public BundleView Bundle(string code) => store.Use(d => View(d, d.Bundle(code)));

    /// <summary>Returns the bundle and the line it was sewn on, so that only screens showing that line refresh.</summary>
    public (BundleView Bundle, int LineId) Scan(string code, ScanInput input) => store.Use(d =>
    {
        var now = clock.Now;
        var bundle = d.Bundle(code);
        var person = d.Operator(input.OperatorCode);
        if (bundle.LineId is { } owner && owner != person.LineId) throw new RuleException("scan.otherLine");
        if (d.Line(person.LineId).OrderId != bundle.OrderId) throw new RuleException("scan.otherOrder", d.Order(bundle.OrderId).Number);
        if (d.Stoppages.Exists(s => s.LineId == person.LineId && s.To is null)) throw new RuleException("scan.lineStopped");
        bundle.Route.Record(input.Sequence, person.Id, input.Good, input.Rejected, now);
        bundle.LineId = person.LineId;
        d.Attendance.Add((person.Id, now.Day()));
        return (View(d, bundle), person.LineId);
    });

    public int Stop(int lineId, string reason) => store.Use(d =>
    {
        d.Line(lineId);
        if (!StopReasons.Contains(reason)) throw new RuleException("stop.reason");
        if (d.Stoppages.Exists(s => s.LineId == lineId && s.To is null)) throw new RuleException("stop.already");
        d.Stoppages.Add(new Stoppage { LineId = lineId, Reason = reason, From = clock.Now });
        return lineId;
    });

    public int Resume(int lineId) => store.Use(d =>
    {
        d.Line(lineId);
        var stop = d.Stoppages.Find(s => s.LineId == lineId && s.To is null) ?? throw new RuleException("stop.running");
        stop.To = clock.Now;
        return lineId;
    });

    public int SetPresent(int operatorId, bool present) => store.Use(d =>
    {
        var person = d.Operators.Find(o => o.Id == operatorId) ?? throw new NotFoundException("operator");
        var key = (person.Id, clock.Now.Day());
        if (present) d.Attendance.Add(key);
        else if (d.Bundles.Values.Any(b => b.Route.Scans.Any(s => s.OperatorId == person.Id && s.At.Day() == key.Item2))) throw new RuleException("attendance.hasWork");
        else d.Attendance.Remove(key);
        return person.LineId;
    });

    private static LineView View(FloorData d, Line line, DateTimeOffset now)
    {
        var order = d.Order(line.OrderId);
        var style = d.StyleOf(order);
        var last = style.LastSequence;
        var today = now.Day();
        var bundles = d.Bundles.Values.Where(b => b.LineId == line.Id && b.OrderId == order.Id).ToList();
        var scans = bundles.SelectMany(b => b.Route.Scans).Where(s => s.At.Day() == today).ToList();
        var made = scans.Where(s => s.Sequence == last).Sum(s => s.Good);
        var present = d.Operators.Count(o => o.LineId == line.Id && d.Attendance.Contains((o.Id, today)));
        var worked = d.Shift.WorkedBy(now.Time());
        var stops = d.Stoppages.Where(s => s.LineId == line.Id && s.From.Day() == today).ToList();
        var stopped = stops.Sum(s => Minutes(d, s, now));
        var open = stops.Find(s => s.To is null);

        // Cut bundles that no line has touched yet wait at the first step.
        var first = style.Operations.Min(o => o.Sequence);
        var notStarted = d.Bundles.Values.Where(b => b.OrderId == order.Id && b.LineId is null).Sum(b => b.Bundle.Pieces);
        var steps = style.Operations.Select(o => (o,
            Waiting: bundles.Sum(b => b.Route.WaitingAt(o.Sequence)) + (o.Sequence == first ? notStarted : 0),
            Done: scans.Where(s => s.Sequence == o.Sequence).Sum(s => s.Good))).ToList();
        // Work piles up in front of the slowest step. The first step is left out: its pile is just cut stock.
        var slowest = steps.Skip(1).MaxBy(s => s.Waiting);
        return new(line.Id, line.Name, order.Number, order.Buyer, style.Name, d.Operators.Count(o => o.LineId == line.Id), present, style.Smv,
            made, LineEfficiency.TargetSoFar(style.Smv, present, line.TargetEfficiency, worked),
            LineEfficiency.TargetSoFar(style.Smv, present, line.TargetEfficiency, d.Shift.Minutes),
            LineEfficiency.Overall(made, style.Smv, present, worked),
            LineEfficiency.WithoutStoppages(made, style.Smv, present, worked, stopped),
            line.TargetEfficiency, (int)stopped, open is null ? null : new(open.Reason, open.From),
            [.. Hours(d, line, style, present, scans.Where(s => s.Sequence == last).ToList(), now)],
            [.. steps.Select(s => new StepView(s.o.Sequence, s.o.Name, s.o.Machine, s.Waiting, s.Done, s.Waiting > 0 && s.o.Sequence == slowest.o.Sequence))]);
    }

    private static IEnumerable<HourView> Hours(FloorData d, Line line, Style style, int present, List<Scan> finished, DateTimeOffset now)
    {
        var target = LineEfficiency.TargetSoFar(style.Smv, present, line.TargetEfficiency, 60);
        for (var from = d.Shift.Start; from < d.Shift.End; from = from.AddHours(1))
        {
            if (from >= d.Shift.BreakFrom && from < d.Shift.BreakTo) continue;
            if (from > now.Time()) yield break;
            var to = from.AddHours(1);
            yield return new(from.ToString("HH:mm", CultureInfo.InvariantCulture), finished.Where(s => s.At.Time() >= from && s.At.Time() < to).Sum(s => s.Good), target, now.Time() < to);
        }
    }

    private static decimal Minutes(FloorData d, Stoppage stop, DateTimeOffset now) =>
        d.Shift.WorkedBy((stop.To ?? now).Time()) - d.Shift.WorkedBy(stop.From.Time());

    /// <summary>What the line could make if its people were seated in the best way, or null when there are too few.</summary>
    private static decimal? Balanced(Style style, int present)
    {
        try { return LineBalancer.Balance([.. style.Operations.Select(o => o.ToDomain())], present).PiecesPerHour; }
        catch (RuleException) { return null; }
    }

    private static BundleView View(FloorData d, BundleTicket b)
    {
        var order = d.Order(b.OrderId);
        var style = d.StyleOf(order);
        var colour = order.Colours.First(c => c.Colour.En == b.Colour);
        var steps = style.Operations.Select(o =>
        {
            var scans = b.Route.Scans.Where(s => s.Sequence == o.Sequence).ToList();
            return new BundleStep(o.Sequence, o.Name, o.Machine, b.Route.WaitingAt(o.Sequence), scans.Sum(s => s.Good), scans.Sum(s => s.Rejected),
                [.. scans.Select(s => s.OperatorId).Distinct().Select(id => d.Operators.First(p => p.Id == id).Name)]);
        }).ToList();
        return new(b.Code, order.Number, style.Name, colour.Colour, colour.Swatch, b.Bundle.Size, b.Bundle.Shade, b.Bundle.RollNumber, b.Bundle.Pieces,
            b.LineId is { } id ? d.Line(id).Name : null, b.Route.IsComplete, steps.Find(s => s.Waiting > 0)?.Sequence, steps);
    }
}
