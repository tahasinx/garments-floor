using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Orders;

namespace GarmentsFloor.Api.Services;

public sealed record BoardJob(int OrderId, int Pieces, int Left, int Sewn, DateOnly? Start, DateOnly? End, bool Running);
public sealed record BoardLine(int Id, Text Name, int People, IReadOnlyList<BoardJob> Jobs);
public sealed record BoardOrder(int Id, string Number, string Buyer, Text Style, string Swatch, int Pieces, int Planned, DateOnly ShipOn, DateOnly? ReadyOn, ShipmentRisk? Risk);
public sealed record BoardView(DateOnly Today, IReadOnlyList<DateOnly> DaysOff, IReadOnlyList<BoardLine> Lines, IReadOnlyList<BoardOrder> Orders);

public sealed class PlanningService(FloorStore store, IFloorClock clock)
{
    private const int DaysShown = 120;

    public BoardView Board() => store.Use(d => View(d, Planner.Queues(d)));

    /// <summary>Shows what a plan would lead to, without saving it.</summary>
    public BoardView Preview(IReadOnlyList<QueueInput> queues) => store.Use(d => View(d, Checked(d, queues)));

    public BoardView Save(IReadOnlyList<QueueInput> queues) => store.Change(c =>
    {
        var d = c.Data;
        var plan = Checked(d, queues);
        var next = SewingService.Next(d.Jobs, j => j.Id);
        foreach (var queue in plan)
        {
            var old = d.Jobs.Where(j => j.LineId == queue.LineId).OrderBy(j => j.Position).ToList();
            if (old.Select(j => new JobInput(j.OrderId, j.Pieces)).SequenceEqual(queue.Jobs)) continue;
            foreach (var job in old) c.Remove(job);
            foreach (var (job, position) in queue.Jobs.Select((j, i) => (j, i)))
                c.Add(new LineJob { Id = next++, LineId = queue.LineId, OrderId = job.OrderId, Pieces = job.Pieces, Position = position });
            var line = d.Line(queue.LineId);
            c.Note("plan.save", line.Name.En, string.Join(", ", queue.Jobs.Select(j => d.Order(j.OrderId).Number)));
            // An idle line takes up the first job it is given.
            if (line.OrderId is null && queue.Jobs.Count > 0) { line.OrderId = queue.Jobs[0].OrderId; c.Update(line); }
        }
        return View(d, plan);
    });

    private static List<QueueInput> Checked(FloorData d, IReadOnlyList<QueueInput> queues)
    {
        if (queues.Select(q => q.LineId).Distinct().Count() != queues.Count) throw new RuleException("plan.lineTwice");
        // Lines the caller leaves out keep the jobs they have.
        var all = Planner.Queues(d).Select(q => queues.FirstOrDefault(n => n.LineId == q.LineId) ?? q).ToList();
        foreach (var queue in queues) d.Line(queue.LineId);
        var sewn = Production.Daily(d).GroupBy(f => (f.LineId, f.OrderId)).ToDictionary(g => g.Key, g => g.Sum(f => f.Good));
        foreach (var queue in all)
        {
            var line = d.Line(queue.LineId);
            if (queue.Jobs.Select(j => j.OrderId).Distinct().Count() != queue.Jobs.Count) throw new RuleException("plan.orderTwice", line.Name.En);
            if (line.OrderId is { } running && (queue.Jobs.Count == 0 || queue.Jobs[0].OrderId != running)) throw new RuleException("plan.runningFirst", d.Order(running).Number);
            foreach (var job in queue.Jobs)
            {
                var done = sewn.GetValueOrDefault((line.Id, job.OrderId));
                if (job.Pieces < 1 || job.Pieces < done) throw new RuleException("plan.belowSewn", d.Order(job.OrderId).Number, Math.Max(1, done));
            }
        }
        foreach (var given in all.SelectMany(q => q.Jobs).GroupBy(j => j.OrderId))
        {
            var order = d.Order(given.Key);
            if (given.Sum(j => (long)j.Pieces) > order.Pieces) throw new RuleException("plan.tooMany", order.Number, order.Pieces);
        }
        return all;
    }

    private BoardView View(FloorData d, IReadOnlyList<QueueInput> queues)
    {
        var today = clock.Now.Day();
        var plan = Planner.Build(d, queues, today);
        return new(today, [.. Enumerable.Range(0, DaysShown).Select(today.AddDays).Where(day => !d.Calendar.IsWorkday(day))],
            [.. d.Lines.Select(l => new BoardLine(l.Id, l.Name, d.Crew(l.Id).Count(),
                [.. plan.Jobs.Where(j => j.LineId == l.Id).Select(j => new BoardJob(j.OrderId, j.Pieces, j.Left, j.Pieces - j.Left, j.Start, j.End, j.OrderId == l.OrderId))]))],
            [.. d.Orders.OrderBy(o => o.ShipOn).Select(o =>
            {
                var view = OrderService.View(d, o, clock.Now, plan);
                // The board always shows what the plan leads to, also for orders that are being packed already.
                var outcome = plan.Orders[o.Id];
                return new BoardOrder(o.Id, o.Number, o.Buyer, view.Style, o.Colours[0].Swatch, o.Pieces, plan.Jobs.Where(j => j.OrderId == o.Id).Sum(j => j.Pieces), o.ShipOn, outcome.ReadyOn, outcome.Risk);
            })]);
    }
}
