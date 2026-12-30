using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Api.Services;

public sealed record LineOutput(Text Line, int Made);
public sealed record DayOutput(DateOnly Day, int Made, bool Today, IReadOnlyList<LineOutput> Lines);
/// <summary>Work that is waiting for somebody. The page shows each person only what their role can do.</summary>
public sealed record WaitingWork(int StoppedLines, int ColoursToPlan, int LaysToCut, int PiecesToFinish, int PiecesToPack, int PiecesToRepair, int PiecesToInspect);
public sealed record OverviewView(DateTimeOffset Now, int Made, int TargetNow, int TargetDay, decimal Efficiency, int Present, int People, decimal FaultsPerHundred, int Faults, WaitingWork Waiting, IReadOnlyList<DayOutput> Days);
public sealed record Hit(string Kind, string Path, Text Title, Text Detail);

public sealed class OverviewService(FloorStore store, SewingService sewing, OrderService orders, QualityService quality)
{
    private const int Workdays = 9;

    public OverviewView Get()
    {
        var floor = sewing.Floor();
        var all = orders.List();
        var today = quality.Summary(1);
        return store.Use(d =>
        {
            var day = floor.Now.Day();
            var last = d.Orders.ToDictionary(o => o.Id, o => d.StyleOf(o).LastSequence);
            var finished = d.Bundles.Values.Where(b => b.LineId is not null)
                .SelectMany(b => b.Route.Scans.Where(s => s.Sequence == last[b.OrderId]).Select(s => (Line: b.LineId!.Value, Day: s.At.Day(), s.Good)))
                .GroupBy(s => (s.Line, s.Day)).ToDictionary(g => g.Key, g => g.Sum(s => s.Good));

            var days = new List<DayOutput>();
            for (var at = day; days.Count < Workdays; at = at.AddDays(-1))
            {
                if (at != day && !d.Calendar.IsWorkday(at)) continue;
                var lines = d.Lines.Select(l => new LineOutput(l.Name, finished.GetValueOrDefault((l.Id, at)))).ToList();
                days.Insert(0, new(at, lines.Sum(l => l.Made), at == day, lines));
            }

            // Lines sew garments of different lengths, so their minutes are added up, never their percentages.
            var worked = d.Shift.WorkedBy(floor.Now.Time());
            var present = floor.Lines.Sum(l => l.Present);
            var minutes = floor.Lines.Sum(l => l.Made * l.Smv);
            var inspected = d.Inspections.Where(i => i.Passed).Sum(i => i.Lot);
            var waiting = new WaitingWork(
                floor.Lines.Count(l => l.Stopped is not null),
                d.Orders.Sum(o => o.Colours.Count(c => !o.Lays.Exists(l => l.Colour == c.Colour.En))),
                d.Orders.Sum(o => o.Lays.Count(l => l.CutAt is null)),
                all.Sum(o => Math.Max(0, o.Sewn - o.InRework - o.Finished)),
                all.Sum(o => o.Finished - o.Packed),
                all.Sum(o => o.InRework),
                all.Sum(o => o.Packed) - inspected);
            return new OverviewView(floor.Now, floor.Lines.Sum(l => l.Made), floor.Lines.Sum(l => l.TargetNow), floor.Lines.Sum(l => l.TargetDay),
                present * worked <= 0 ? 0 : minutes / (present * worked), present, floor.Lines.Sum(l => l.Operators), today.PerHundred, today.Defects, waiting, days);
        });
    }

    /// <summary>Finds orders, bundles and operators by the few letters people remember.</summary>
    public IReadOnlyList<Hit> Search(string? text) => store.Use(d =>
    {
        var q = text?.Trim() ?? "";
        if (q.Length < 2) return [];
        bool Has(params string[] fields) => fields.Any(f => f.Contains(q, StringComparison.OrdinalIgnoreCase));
        static Text Same(string s) => new(s, s);
        var found = new List<Hit>();
        found.AddRange(d.Orders.Where(o => Has(o.Number, o.Buyer, d.StyleOf(o).Name.En, d.StyleOf(o).Name.Bn, d.StyleOf(o).Code)).Take(5)
            .Select(o => new Hit("order", $"/orders/{o.Id}", Same(o.Number), new($"{o.Buyer}, {d.StyleOf(o).Name.En}", $"{o.Buyer}, {d.StyleOf(o).Name.Bn}"))));
        found.AddRange(d.Operators.Where(o => Has(o.Code, o.Name.En, o.Name.Bn)).Take(5)
            .Select(o => new Hit("operator", $"/lines/{o.LineId}", o.Name, new($"{o.Code}, {d.Line(o.LineId).Name.En}", $"{o.Code}, {d.Line(o.LineId).Name.Bn}"))));
        found.AddRange(d.Bundles.Values.Where(b => b.Code.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(5)
            .Select(b => new Hit("bundle", $"/scan/{b.Code}", Same(b.Code), Same($"{d.Order(b.OrderId).Number}, {b.Bundle.Size}"))));
        return found;
    });
}
