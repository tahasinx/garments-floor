using System.Globalization;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Api.Services;

public sealed record LineView(
    int Id, Text Name, int? OrderId, string? OrderNumber, string? Buyer, Text? Style, int Operators, int Present, decimal Smv,
    int Made, int TargetNow, int TargetDay, decimal Efficiency, decimal EfficiencyRunning, decimal TargetEfficiency,
    int StoppedMinutes, StopView? Stopped, IReadOnlyList<HourView> Hours, IReadOnlyList<StepView> Steps);
public sealed record StopView(string Reason, string? Machine, DateTimeOffset From);
public sealed record HourView(string From, int Made, int Target, bool Current);
public sealed record StepView(int Sequence, Text Name, string Machine, int Waiting, int Done, bool Slowest);
public sealed record FloorView(DateTimeOffset Now, bool ShiftOver, IReadOnlyList<LineView> Lines);
public sealed record PersonView(int Id, string Code, Text Name, bool Present, int Pieces, int? Seat);
public sealed record StoppageView(string Reason, string? Machine, DateTimeOffset From, DateTimeOffset? To, int Minutes);
public sealed record MachineChoice(int Id, string Code, string Kind);
public sealed record LearningView(double Start, double Level, IReadOnlyList<double> Done, IReadOnlyList<double> Expected);
public sealed record LineDetail(LineView Line, decimal? BalancedPerHour, IReadOnlyList<PersonView> People, IReadOnlyList<StoppageView> Stoppages, IReadOnlyList<MachineChoice> Machines, LearningView? Learning, NextJob? Next);
public sealed record NextJob(int OrderId, string Number, Text Style, int Pieces);

public sealed record StepCapacity(int Sequence, Text Name, double Before, double After);
public sealed record MoveView(int OperatorId, string Code, Text Name, Text? From, Text To, int ToSequence, int Efficiency);
public sealed record RebalanceView(double Before, double After, IReadOnlyList<StepCapacity> Steps, IReadOnlyList<MoveView> Moves);
public sealed record SeatInput(int OperatorId, int Sequence);

public sealed record BundleStep(int Sequence, Text Name, string Machine, int Waiting, int Good, int Rejected, IReadOnlyList<Text> By);
public sealed record BundleView(string Code, string OrderNumber, Text Style, Text Colour, string Swatch, string Size, string Shade, string Roll, int Pieces, int? LineId, Text? Line, bool Complete, int? Next, IReadOnlyList<BundleStep> Steps);
/// <summary>AgeSeconds is how long ago the scan was made. An age works even when the phone's clock is wrong.</summary>
public sealed record ScanInput(string OperatorCode, int Sequence, int Good, int Rejected, Guid? Id = null, double AgeSeconds = 0);
public sealed record QueuedScan(Guid Id, string Code, string OperatorCode, int Sequence, int Good, int Rejected, double AgeSeconds);
public sealed record ScanOutcome(Guid Id, string Status, string? Error, IReadOnlyList<string> Values);
public sealed record OfflinePack(int LineId, IReadOnlyList<OfflinePerson> People, IReadOnlyList<BundleView> Bundles);
public sealed record OfflinePerson(string Code, Text Name);

public sealed class SewingService(FloorStore store, IFloorClock clock)
{
    public static readonly string[] StopReasons = ["machine", "material", "power", "quality", "changeover", "absence"];
    public static readonly string[] MachineKinds = ["lockstitch", "overlock", "flatlock", "buttonhole", "bartack", "manual"];
    private static readonly TimeSpan OldestScan = TimeSpan.FromHours(72);
    private const int OfflineBundles = 150;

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
        var today = d.Scans.Where(s => s.At.Day() == now.Day()).ToLookup(s => s.OperatorId);
        var next = d.Jobs.Where(j => j.LineId == id && j.OrderId != line.OrderId).MinBy(j => j.Position);
        var seats = Seats(d, line);
        return new LineDetail(view, line.OrderId is { } order ? Balanced(d.StyleOf(d.Order(order)), view.Present) : null,
            [.. d.Crew(id).Select(o => new PersonView(o.Id, o.Code, o.Name, d.Attendance.Contains((o.Id, now.Day())), today[o.Id].Sum(s => s.Good), seats.TryGetValue(o.Id, out var seat) ? seat : null))],
            [.. d.Stoppages.Where(s => s.LineId == id && s.From.Day() == now.Day()).OrderByDescending(s => s.From)
                .Select(s => new StoppageView(s.Reason, MachineCode(d, s), s.From, s.To, (int)Minutes(d, s, now)))],
            [.. d.Machines.Where(m => m.LineId == id && m.Active).Select(m => new MachineChoice(m.Id, m.Code, m.Kind))],
            Learning(d, line, now.Day()),
            next is null ? null : new(next.OrderId, d.Order(next.OrderId).Number, d.StyleOf(d.Order(next.OrderId)).Name, next.Pieces));
    });

    public BundleView Bundle(string code) => store.Use(d => View(d, d.Bundle(code)));

    /// <summary>Returns the bundle and the line it was sewn on, so that only screens showing that line refresh.</summary>
    public (BundleView Bundle, int LineId) Scan(string code, ScanInput input) => store.Change(c =>
    {
        var id = input.Id ?? Guid.NewGuid();
        // The answer to a scan can get lost on the way back. The phone sends it again, and gets the same answer.
        if (c.Data.ScanIds.Contains(id)) { var known = c.Data.Bundle(code); return (View(c.Data, known), known.LineId!.Value); }
        var bundle = Save(c, id, code, input.OperatorCode, input.Sequence, input.Good, input.Rejected, input.AgeSeconds);
        return (View(c.Data, bundle), bundle.LineId!.Value);
    });

    /// <summary>
    /// Takes in what a phone collected without a network. Each scan stands alone: one that breaks a rule is handed
    /// back with the reason, and the rest are still saved.
    /// </summary>
    public (IReadOnlyList<ScanOutcome> Outcomes, IReadOnlyList<int> Lines) Sync(IReadOnlyList<QueuedScan> scans)
    {
        if (scans.Count > 500) throw new RuleException("scan.tooManyAtOnce", 500);
        var lines = new HashSet<int>();
        // Oldest first, so that a bundle's steps arrive in the order they were sewn.
        var done = scans.OrderByDescending(s => s.AgeSeconds).Select(s =>
        {
            try
            {
                return store.Change(c =>
                {
                    if (c.Data.ScanIds.Contains(s.Id)) return new ScanOutcome(s.Id, "duplicate", null, []);
                    lines.Add(Save(c, s.Id, s.Code, s.OperatorCode, s.Sequence, s.Good, s.Rejected, s.AgeSeconds).LineId!.Value);
                    return new ScanOutcome(s.Id, "saved", null, []);
                });
            }
            catch (RuleException e) { return new ScanOutcome(s.Id, "refused", e.Code, [.. e.Values.Select(v => v.ToString()!)]); }
            catch (NotFoundException e) { return new ScanOutcome(s.Id, "refused", $"notFound.{e.What}", []); }
        }).ToList();
        return (done, [.. lines]);
    }

    /// <summary>Everything a phone needs to go on scanning for one line while the network is gone.</summary>
    public OfflinePack Offline(int lineId) => store.Use(d =>
    {
        var line = d.Line(lineId);
        var open = d.Bundles.Values.Where(b => b.LineId == lineId && !b.Route.IsComplete);
        var next = d.Bundles.Values.Where(b => b.LineId is null && b.OrderId == line.OrderId).OrderBy(b => b.Number).Take(OfflineBundles);
        return new OfflinePack(lineId, [.. d.Crew(lineId).Select(o => new OfflinePerson(o.Code, o.Name))], [.. open.Concat(next).Select(b => View(d, b))]);
    });

    public int Stop(int lineId, string reason, int? machineId) => store.Change(c =>
    {
        var d = c.Data;
        var line = d.Line(lineId);
        if (!StopReasons.Contains(reason)) throw new RuleException("stop.reason");
        if (d.Stoppages.Exists(s => s.LineId == lineId && s.To is null)) throw new RuleException("stop.already");
        var machine = machineId is { } id && reason == "machine" ? d.Machine(id) : null;
        if (machine is not null && machine.LineId != lineId) throw new RuleException("stop.otherMachine");
        c.Add(new Stoppage { Id = Next(d.Stoppages, s => s.Id), LineId = lineId, Reason = reason, MachineId = machine?.Id, From = clock.Now });
        c.Note("line.stop", line.Name.En, reason, machine?.Code ?? "");
        return lineId;
    });

    public int Resume(int lineId) => store.Change(c =>
    {
        var line = c.Data.Line(lineId);
        var stop = c.Data.Stoppages.Find(s => s.LineId == lineId && s.To is null) ?? throw new RuleException("stop.running");
        stop.To = clock.Now;
        c.Update(stop);
        c.Note("line.resume", line.Name.En, (int)Minutes(c.Data, stop, clock.Now));
        return lineId;
    });

    public int SetPresent(int operatorId, bool present) => store.Change(c =>
    {
        var d = c.Data;
        var person = d.Operator(operatorId);
        var row = new Attendance { OperatorId = person.Id, Day = clock.Now.Day() };
        var was = d.Attendance.Contains((row.OperatorId, row.Day));
        if (was == present) return person.LineId;
        if (present) c.Add(row);
        else if (d.Scans.Exists(s => s.OperatorId == person.Id && s.At.Day() == row.Day)) throw new RuleException("attendance.hasWork");
        else c.Remove(row);
        c.Note(present ? "operator.present" : "operator.absent", person.Code);
        return person.LineId;
    });

    public RebalanceView Rebalance(int lineId) => store.Use(d =>
    {
        var line = d.Line(lineId);
        var style = d.StyleOf(d.Order(line.OrderId ?? throw new RuleException("line.idle")));
        var today = clock.Now.Day();
        var people = d.Crew(lineId).Where(o => d.Attendance.Contains((o.Id, today))).ToList();
        var speeds = Speeds(d, people, today);
        var plan = Rebalancer.Suggest([.. style.Operations.Select(o => o.ToDomain())], [.. people.Select(p => new Sewer(p.Id, speeds[p.Id], Machines(d, p)))], Seats(d, line));
        return new RebalanceView(plan.Before, plan.After, [.. style.Operations.Select(o => new StepCapacity(o.Sequence, o.Name, plan.CapacityBefore[o.Sequence], plan.CapacityAfter[o.Sequence]))],
            [.. plan.Moves.Select(m =>
            {
                var person = d.Operator(m.OperatorId);
                return new MoveView(person.Id, person.Code, person.Name, m.From == 0 ? null : style.Operation(m.From).Name, style.Operation(m.To).Name, m.To, (int)Math.Round(speeds[person.Id] * 100));
            })]);
    });

    public int Seat(int lineId, IReadOnlyList<SeatInput> seats) => store.Change(c =>
    {
        var d = c.Data;
        var line = d.Line(lineId);
        var style = d.StyleOf(d.Order(line.OrderId ?? throw new RuleException("line.idle")));
        foreach (var seat in seats)
        {
            var person = d.Operator(seat.OperatorId);
            if (person.LineId != lineId) throw new RuleException("seat.otherLine", person.Code);
            var step = style.Operations.FirstOrDefault(o => o.Sequence == seat.Sequence) ?? throw new RuleException("scan.notOnRoute", seat.Sequence);
            if (!Machines(d, person).Contains(step.Machine)) throw new RuleException("seat.untrained", person.Code);
        }
        foreach (var seat in seats)
        {
            var person = d.Operator(seat.OperatorId);
            person.Seat = seat.Sequence;
            c.Update(person);
            c.Note("operator.seat", person.Code, style.Operation(seat.Sequence).Name.En);
        }
        return lineId;
    });

    /// <summary>Ends the order on this line and starts the next one in its queue.</summary>
    public int StartNext(int lineId) => store.Change(c =>
    {
        var d = c.Data;
        var line = d.Line(lineId);
        var next = d.Jobs.Where(j => j.LineId == lineId && j.OrderId != line.OrderId).MinBy(j => j.Position) ?? throw new RuleException("line.noNext");
        foreach (var old in d.Jobs.Where(j => j.LineId == lineId && j.OrderId == line.OrderId).ToList()) c.Remove(old);
        // Seats belong to the old style's steps.
        foreach (var person in d.Crew(lineId).Where(p => p.Seat is not null).ToList()) { person.Seat = null; c.Update(person); }
        line.OrderId = next.OrderId;
        c.Update(line);
        c.Note("line.next", line.Name.En, d.Order(next.OrderId).Number);
        return lineId;
    });

    private BundleTicket Save(FloorChange c, Guid id, string code, string operatorCode, int sequence, int good, int rejected, double ageSeconds)
    {
        var d = c.Data;
        var age = TimeSpan.FromSeconds(double.IsFinite(ageSeconds) ? Math.Clamp(ageSeconds, 0, OldestScan.TotalSeconds + 1) : 0);
        if (age > OldestScan) throw new RuleException("scan.tooOld", (int)OldestScan.TotalHours);
        var at = clock.Now - age;
        var bundle = d.Bundle(code);
        var person = d.Operator(operatorCode);
        if (bundle.LineId is { } owner && owner != person.LineId) throw new RuleException("scan.otherLine");
        // A bundle already on the line may be finished after the line has moved on to another order.
        if (bundle.LineId is null && d.Line(person.LineId).OrderId != bundle.OrderId) throw new RuleException("scan.otherOrder", d.Order(bundle.OrderId).Number);
        if (d.Stoppages.Exists(s => s.LineId == person.LineId && s.From <= at && (s.To is null || at < s.To))) throw new RuleException("scan.lineStopped");
        // Asked of a copy of the rule before anything changes: a refused scan must leave no trace.
        if (good < 0 || rejected < 0 || good + rejected == 0) throw new RuleException("scan.quantity");
        var waiting = bundle.Route.WaitingAt(sequence);
        if (good + rejected > waiting) throw new RuleException("scan.tooMany", waiting);

        if (bundle.LineId is null) { bundle.LineId = person.LineId; c.Update(bundle); }
        c.Add(new ScanRow { Id = d.Scans.Count == 0 ? 1 : d.Scans[^1].Id + 1, ClientId = id, BundleCode = bundle.Code, Sequence = sequence, OperatorId = person.Id, Good = good, Rejected = rejected, At = at, SavedBy = c.By });
        if (!d.Attendance.Contains((person.Id, at.Day()))) c.Add(new Attendance { OperatorId = person.Id, Day = at.Day() });
        return bundle;
    }

    internal static int Next<T>(IEnumerable<T> rows, Func<T, int> id) => rows.Select(id).DefaultIfEmpty().Max() + 1;

    internal static string? MachineCode(FloorData d, Stoppage s) => s.MachineId is { } id ? d.Machine(id).Code : null;

    /// <summary>Where people sit: the seat a supervisor gave them, or else the step they last worked at.</summary>
    private static Dictionary<int, int> Seats(FloorData d, Line line)
    {
        if (line.OrderId is not { } order) return [];
        var crew = d.Crew(line.Id).ToList();
        var seats = crew.Where(p => p.Seat is not null).ToDictionary(p => p.Id, p => p.Seat!.Value);
        var missing = crew.Select(p => p.Id).Where(id => !seats.ContainsKey(id)).ToHashSet();
        for (var i = d.Scans.Count - 1; i >= 0 && missing.Count > 0; i--)
        {
            var scan = d.Scans[i];
            if (missing.Contains(scan.OperatorId) && d.Bundles[scan.BundleCode].OrderId == order) { seats[scan.OperatorId] = scan.Sequence; missing.Remove(scan.OperatorId); }
        }
        return seats;
    }

    internal static HashSet<string> Machines(FloorData d, Operator person)
    {
        var machines = person.Machines.ToHashSet();
        foreach (var scan in d.Scans) if (scan.OperatorId == person.Id) machines.Add(d.StyleOf(d.Order(d.Bundles[scan.BundleCode].OrderId)).Operation(scan.Sequence).Machine);
        return machines;
    }

    /// <summary>Standard minutes sewn for every minute present, over the last ten days. Someone new counts as average.</summary>
    private static Dictionary<int, double> Speeds(FloorData d, List<Operator> people, DateOnly today)
    {
        var from = today.AddDays(-10);
        var minutes = people.ToDictionary(p => p.Id, _ => 0.0);
        foreach (var scan in d.Scans)
        {
            if (!minutes.ContainsKey(scan.OperatorId) || scan.At.Day() < from || scan.At.Day() >= today) continue;
            minutes[scan.OperatorId] += scan.Good * (double)d.StyleOf(d.Order(d.Bundles[scan.BundleCode].OrderId)).Operation(scan.Sequence).Smv;
        }
        var speeds = people.ToDictionary(p => p.Id, p =>
        {
            var days = d.Attendance.Count(a => a.OperatorId == p.Id && a.Day >= from && a.Day < today);
            return days == 0 || minutes[p.Id] <= 0 ? double.NaN : Math.Clamp(minutes[p.Id] / (days * d.Shift.Minutes), 0.2, 1.5);
        });
        var known = speeds.Values.Where(s => !double.IsNaN(s)).ToList();
        var average = known.Count == 0 ? 0.6 : known.Average();
        return speeds.ToDictionary(s => s.Key, s => double.IsNaN(s.Value) ? average : s.Value);
    }

    private static LearningView? Learning(FloorData d, Line line, DateOnly today)
    {
        if (line.OrderId is not { } order) return null;
        var done = Production.History(d, Production.Daily(d), line.Id, order, today).Select(h => h.Efficiency).ToList();
        if (LearnedCurve.Fit(done) is not { } fit) return null;
        return new(fit.Curve.Start, fit.Level, done, [.. Enumerable.Range(1, done.Count + 3).Select(day => fit.Level * fit.Curve.At(day))]);
    }

    internal static LineView View(FloorData d, Line line, DateTimeOffset now)
    {
        var today = now.Day();
        var crew = d.Crew(line.Id).ToList();
        var present = crew.Count(o => d.Attendance.Contains((o.Id, today)));
        var worked = d.Shift.WorkedBy(now.Time());
        var stops = d.Stoppages.Where(s => s.LineId == line.Id && s.From.Day() == today).ToList();
        var stopped = stops.Sum(s => Minutes(d, s, now));
        // A line left standing overnight is still standing.
        var open = d.Stoppages.Find(s => s.LineId == line.Id && s.To is null);
        var stop = open is null ? null : new StopView(open.Reason, MachineCode(d, open), open.From);
        if (line.OrderId is not { } orderId) return new(line.Id, line.Name, null, null, null, null, crew.Count, present, 0, 0, 0, 0, 0, 0, line.TargetEfficiency, (int)stopped, stop, [], []);

        var order = d.Order(orderId);
        var style = d.StyleOf(order);
        var last = style.LastSequence;
        var bundles = d.Bundles.Values.Where(b => b.LineId == line.Id && b.OrderId == order.Id).ToList();
        var scans = bundles.SelectMany(b => b.Route.Scans).Where(s => s.At.Day() == today).ToList();
        var made = scans.Where(s => s.Sequence == last).Sum(s => s.Good);

        // Cut bundles that no line has touched yet wait at the first step.
        var first = style.Operations.Min(o => o.Sequence);
        var notStarted = d.Bundles.Values.Where(b => b.OrderId == order.Id && b.LineId is null).Sum(b => b.Bundle.Pieces);
        var steps = style.Operations.Select(o => (o,
            Waiting: bundles.Sum(b => b.Route.WaitingAt(o.Sequence)) + (o.Sequence == first ? notStarted : 0),
            Done: scans.Where(s => s.Sequence == o.Sequence).Sum(s => s.Good))).ToList();
        // Work piles up in front of the slowest step. The first step is left out: its pile is just cut stock.
        var slowest = steps.Skip(1).Select(s => (Sequence: (int?)s.o.Sequence, s.Waiting)).DefaultIfEmpty().MaxBy(s => s.Waiting).Sequence;
        return new(line.Id, line.Name, order.Id, order.Number, order.Buyer, style.Name, crew.Count, present, style.Smv,
            made, LineEfficiency.TargetSoFar(style.Smv, present, line.TargetEfficiency, worked),
            LineEfficiency.TargetSoFar(style.Smv, present, line.TargetEfficiency, d.Shift.Minutes),
            LineEfficiency.Overall(made, style.Smv, present, worked),
            LineEfficiency.WithoutStoppages(made, style.Smv, present, worked, stopped),
            line.TargetEfficiency, (int)stopped, stop,
            [.. Hours(d, line, style, present, scans.Where(s => s.Sequence == last).ToList(), now)],
            [.. steps.Select(s => new StepView(s.o.Sequence, s.o.Name, s.o.Machine, s.Waiting, s.Done, s.Waiting > 0 && s.o.Sequence == slowest))]);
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

    internal static decimal Minutes(FloorData d, Stoppage stop, DateTimeOffset now)
    {
        var end = stop.To ?? now;
        // Counts the first day only: what a line loses overnight is not working time.
        return d.Shift.WorkedBy(end.Day() > stop.From.Day() ? d.Shift.End : end.Time()) - d.Shift.WorkedBy(stop.From.Time());
    }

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
                [.. scans.Select(s => s.OperatorId).Distinct().Select(id => d.Operator(id).Name)]);
        }).ToList();
        return new(b.Code, order.Number, style.Name, colour.Colour, colour.Swatch, b.Size, b.Shade, b.RollNumber, b.Bundle.Pieces,
            b.LineId, b.LineId is { } id ? d.Line(id).Name : null, b.Route.IsComplete, steps.Find(s => s.Waiting > 0)?.Sequence, steps);
    }
}
