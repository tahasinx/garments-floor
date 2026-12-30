using GarmentsFloor.Api.Data;
using GarmentsFloor.Api.Services;
using GarmentsFloor.Domain;

namespace GarmentsFloor.Api.Live;

/// <summary>Plays the invented operators: makes their scans when the demo clock reaches them. A stopped line makes none.</summary>
public sealed class DemoFloor(DemoData demo, SewingService sewing, FloorNews news, IFloorClock clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var waiting = demo.Future.GroupBy(s => s.LineId).ToDictionary(g => g.Key, g => new Queue<FutureScan>(g));
        var late = waiting.Keys.ToDictionary(id => id, _ => TimeSpan.Zero);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        var before = clock.Now;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var now = clock.Now;
            var stopped = sewing.Floor().Lines.Where(l => l.Stopped is not null).Select(l => l.Id).ToHashSet();
            foreach (var (line, scans) in waiting)
            {
                if (stopped.Contains(line)) { late[line] += now - before; continue; }
                var any = false;
                while (scans.TryPeek(out var next) && next.At + late[line] <= now)
                {
                    scans.Dequeue();
                    // A visitor may have scanned this bundle first. Then the operator simply moves on.
                    try { sewing.Scan(next.BundleCode, new(next.OperatorCode, next.Sequence, next.Good, next.Rejected)); any = true; }
                    catch (Exception e) when (e is RuleException or NotFoundException) { }
                }
                if (any) await news.Line(line);
            }
            before = now;
        }
    }
}
