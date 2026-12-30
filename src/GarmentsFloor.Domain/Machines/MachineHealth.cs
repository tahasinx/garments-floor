namespace GarmentsFloor.Domain.Machines;

public enum MachineState { Good, DueSoon, Overdue, Failing }
public sealed record Health(MachineState State, DateOnly ServiceOn, int Breakdowns, int LostMinutes, double? DaysBetweenBreakdowns);
public sealed record Breakdown(DateOnly Day, int Minutes);

public static class MachineHealth
{
    public const int Window = 30, TooMany = 3, Soon = 3;

    /// <summary>
    /// A machine is due by the calendar, unless it keeps breaking down: three times since its last service, within
    /// thirty days, brings the next service forward to today.
    /// </summary>
    public static Health Assess(int serviceEveryDays, DateOnly lastService, IEnumerable<Breakdown> breakdowns, DateOnly today)
    {
        if (serviceEveryDays < 1) throw new RuleException("machine.interval");
        var from = today.AddDays(-Window);
        var recent = breakdowns.Where(b => b.Day > from && b.Day <= today).OrderBy(b => b.Day).ToList();
        var sinceService = recent.Count(b => b.Day > lastService);
        var due = lastService.AddDays(serviceEveryDays);
        var state = sinceService >= TooMany ? MachineState.Failing
            : due <= today ? MachineState.Overdue
            : due <= today.AddDays(Soon) ? MachineState.DueSoon : MachineState.Good;
        double? between = recent.Count < 2 ? null : (recent[^1].Day.DayNumber - recent[0].Day.DayNumber) / (double)(recent.Count - 1);
        return new(state, state == MachineState.Failing && due > today ? today : due, recent.Count, recent.Sum(b => b.Minutes), between);
    }
}
