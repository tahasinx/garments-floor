using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Orders;

namespace GarmentsFloor.Api.Services;

public sealed record AlertView(int Id, string Kind, Text Name, string Path, int Value, int Limit, DateTimeOffset At, string? SeenBy, DateTimeOffset? SeenAt, DateTimeOffset? EscalatedAt, DateTimeOffset? EndedAt);
public sealed record AlertsView(int New, IReadOnlyList<AlertView> Open, IReadOnlyList<AlertView> Ended);
public sealed record RuleView(string Kind, int Limit, int EscalateAfter, bool Enabled);

/// <summary>
/// Watches the floor by the manager's rules. An alert goes to the person who can act on it, and on to the
/// manager when it is left alone for too long. It ends by itself once the trouble is over.
/// </summary>
public sealed class AlertService(FloorStore store, IFloorClock clock)
{
    private const int FirstHour = 60;

    public static readonly IReadOnlyList<(string Kind, int Limit, int EscalateAfter)> Defaults =
        [("lineStopped", 5, 10), ("lineBehind", 10, 30), ("pileUp", 100, 45), ("faultRate", 5, 30), ("shipmentLate", 0, 240), ("serviceDue", 0, 480)];

    private sealed record Trouble(string Kind, string Subject, Role For, string Path, Text Name, int Value);

    /// <summary>Returns true when somebody's list of alerts changed.</summary>
    public bool Check() => store.Change(c =>
    {
        var d = c.Data;
        var now = clock.Now;
        var changed = false;
        var troubles = Find(d, now).ToDictionary(t => (t.Kind, t.Subject));
        foreach (var alert in d.Alerts.Where(a => a.EndedAt is null).ToList())
        {
            if (!troubles.Remove((alert.Kind, alert.Subject), out var still))
            {
                alert.EndedAt = now;
                c.Update(alert);
                changed = true;
                continue;
            }
            var rule = d.Rules.First(r => r.Kind == alert.Kind);
            if (alert.SeenAt is null && alert.EscalatedAt is null && (now - alert.At).TotalMinutes >= rule.EscalateAfter)
            {
                alert.EscalatedAt = now;
                c.Update(alert);
                changed = true;
            }
            if (alert.Value != still.Value) { alert.Value = still.Value; c.Update(alert); changed = true; }
        }
        foreach (var t in troubles.Values)
        {
            c.Add(new Alert { Id = SewingService.Next(d.Alerts, a => a.Id), Kind = t.Kind, Subject = t.Subject, For = t.For, Path = t.Path, Name = t.Name, Value = t.Value, At = now });
            changed = true;
        }
        return changed;
    });

    public AlertsView List(Role role) => store.Use(d =>
    {
        var mine = d.Alerts.Where(a => For(a, role)).ToList();
        AlertView View(Alert a) => new(a.Id, a.Kind, a.Name, a.Path, a.Value, d.Rules.First(r => r.Kind == a.Kind).Limit, a.At, a.SeenBy, a.SeenAt, a.EscalatedAt, a.EndedAt);
        var open = mine.Where(a => a.EndedAt is null).OrderBy(a => a.SeenAt is not null).ThenBy(a => a.EscalatedAt is null).ThenByDescending(a => a.At).Select(View).ToList();
        return new AlertsView(open.Count(a => a.SeenAt is null), open, [.. mine.Where(a => a.EndedAt is not null).OrderByDescending(a => a.EndedAt).Take(20).Select(View)]);
    });

    /// <summary>"I am on it." Stops the alert from going up to the manager.</summary>
    public AlertsView See(int id, Role role)
    {
        store.Change(c =>
        {
            var alert = c.Data.Alerts.Find(a => a.Id == id && For(a, role)) ?? throw new NotFoundException("alert");
            if (alert.SeenAt is not null) throw new RuleException("alert.seen", alert.SeenBy!);
            (alert.SeenBy, alert.SeenAt) = (c.By, clock.Now);
            c.Update(alert);
            c.Note("alert.see", alert.Name.En, alert.Kind);
            return 0;
        });
        return List(role);
    }

    public IReadOnlyList<RuleView> Rules() => store.Use(d => Defaults.Select(x => d.Rules.First(r => r.Kind == x.Kind)).Select(r => new RuleView(r.Kind, r.Limit, r.EscalateAfter, r.Enabled)).ToList());

    public IReadOnlyList<RuleView> SaveRule(RuleView input)
    {
        store.Change(c =>
        {
            var rule = c.Data.Rules.Find(r => r.Kind == input.Kind) ?? throw new NotFoundException("rule");
            if (input.Limit is < 0 or > 10_000 || input.EscalateAfter is < 1 or > 10_000) throw new RuleException("alert.limits");
            (rule.Limit, rule.EscalateAfter, rule.Enabled) = (input.Limit, input.EscalateAfter, input.Enabled);
            c.Update(rule);
            c.Note("alert.rule", rule.Kind, rule.Limit, rule.EscalateAfter);
            return 0;
        });
        return Rules();
    }

    /// <summary>A manager sees everything. Everyone else sees what they can do something about.</summary>
    private static bool For(Alert a, Role role) => role == Role.Manager || a.For == role;

    private static IEnumerable<Trouble> Find(FloorData d, DateTimeOffset now)
    {
        var rules = d.Rules.Where(r => r.Enabled).ToDictionary(r => r.Kind, r => r.Limit);
        var worked = d.Shift.WorkedBy(now.Time());
        var working = d.Calendar.IsWorkday(now.Day()) && worked > 0 && now.Time() <= d.Shift.End;
        foreach (var line in d.Lines.Where(_ => working))
        {
            var view = SewingService.View(d, line, now);
            var (subject, path) = ($"line/{line.Id}", $"/lines/{line.Id}");
            if (view.Stopped is { } stop && rules.TryGetValue("lineStopped", out var minutes))
            {
                var standing = (int)(d.Shift.WorkedBy(now.Time()) - (stop.From.Day() < now.Day() ? 0 : d.Shift.WorkedBy(stop.From.Time())));
                if (standing >= minutes) yield return new("lineStopped", subject, Role.Supervisor, path, line.Name, standing);
            }
            // Early in the morning a line is always behind: nothing has reached the last step yet.
            if (rules.TryGetValue("lineBehind", out var percent) && worked >= FirstHour && view.TargetNow > 0)
            {
                var behind = (view.TargetNow - view.Made) * 100 / view.TargetNow;
                if (behind >= percent && behind > 0) yield return new("lineBehind", subject, Role.Supervisor, path, line.Name, behind);
            }
            if (rules.TryGetValue("pileUp", out var pieces) && view.Steps.FirstOrDefault(s => s.Slowest) is { } slow && slow.Waiting >= Math.Max(1, pieces))
                yield return new("pileUp", subject, Role.Supervisor, path, new($"{line.Name.En}, {slow.Name.En}", $"{line.Name.Bn}, {slow.Name.Bn}"), slow.Waiting);
            if (rules.TryGetValue("faultRate", out var rate) && line.OrderId is { } order)
            {
                var since = now.AddMinutes(-60);
                var last = d.StyleOf(d.Order(order)).LastSequence;
                var sewn = d.Scans.Where(s => s.At >= since && s.Sequence == last && d.Bundles[s.BundleCode] is { } b && b.LineId == line.Id && b.OrderId == order).Sum(s => s.Good);
                var faults = d.Defects.Where(x => x.LineId == line.Id && x.At >= since).Sum(x => x.Pieces);
                // A handful of pieces says nothing about a rate.
                if (sewn >= 20 && faults * 100 / sewn is var per && per >= Math.Max(1, rate)) yield return new("faultRate", subject, Role.Quality, "/quality", line.Name, per);
            }
        }
        if (rules.TryGetValue("shipmentLate", out var days))
        {
            var plan = Planner.Build(d, Planner.Queues(d), now.Day());
            foreach (var order in d.Orders.Where(o => o.At(Stage.Packed) < o.Pieces))
            {
                var view = OrderService.View(d, order, now, plan);
                var late = view.ReadyOn is { } ready ? ready.DayNumber - order.ShipOn.DayNumber : view.Risk == ShipmentRisk.Stalled || now.Day() > order.ShipOn ? Math.Max(1, now.Day().DayNumber - order.ShipOn.DayNumber) : 0;
                if (late > days) yield return new("shipmentLate", $"order/{order.Id}", Role.Manager, "/planning", new(order.Number, order.Number), late);
            }
        }
        if (rules.ContainsKey("serviceDue"))
            foreach (var machine in MaintenanceService.Due(d, now.Day()))
                yield return new("serviceDue", $"machine/{machine.Id}", Role.Supervisor, "/machines", new(machine.Code, machine.Code), MaintenanceService.Health(d, machine, now.Day()).Breakdowns);
    }
}
