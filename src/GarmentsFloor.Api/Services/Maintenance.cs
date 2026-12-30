using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Machines;

namespace GarmentsFloor.Api.Services;

public sealed record MachineView(int Id, string Code, string Kind, int LineId, Text Line, int ServiceEveryDays, DateOnly LastService, DateOnly ServiceOn, MachineState State, int Breakdowns, int LostMinutes, double? DaysBetween, bool Active, IReadOnlyList<ServiceView> History);
public sealed record ServiceView(DateOnly Day, string Note, string By);
public sealed record MachinesView(int Due, int LostMinutes, IReadOnlyList<MachineView> Machines);
public sealed record MachineInput(string Code, string Kind, int LineId, int ServiceEveryDays, bool Active = true);
public sealed record ServiceInput(string Note);

public sealed class MaintenanceService(FloorStore store, IFloorClock clock)
{
    public MachinesView List() => store.Use(d =>
    {
        var machines = d.Machines.Select(m => View(d, m, clock.Now.Day())).OrderByDescending(m => m.Active).ThenByDescending(m => m.State).ThenBy(m => m.ServiceOn).ToList();
        return new MachinesView(machines.Count(m => m.Active && m.State >= MachineState.Overdue), machines.Sum(m => m.LostMinutes), machines);
    });

    public MachineView Add(MachineInput input) => store.Change(c =>
    {
        var d = c.Data;
        Check(d, input);
        var code = (input.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length is 0 or > 20) throw new RuleException("machine.code");
        if (d.Machines.Exists(m => m.Code == code)) throw new RuleException("machine.codeTaken", code);
        var machine = c.Add(new Machine { Id = SewingService.Next(d.Machines, m => m.Id), Code = code, Kind = input.Kind, LineId = input.LineId, ServiceEveryDays = input.ServiceEveryDays, LastService = clock.Now.Day() });
        c.Note("machine.add", code, input.Kind);
        return View(d, machine, clock.Now.Day());
    });

    public MachineView Update(int id, MachineInput input) => store.Change(c =>
    {
        Check(c.Data, input);
        var machine = c.Data.Machine(id);
        (machine.Kind, machine.LineId, machine.ServiceEveryDays, machine.Active) = (input.Kind, input.LineId, input.ServiceEveryDays, input.Active);
        c.Update(machine);
        c.Note("machine.change", machine.Code);
        return View(c.Data, machine, clock.Now.Day());
    });

    public MachineView Service(int id, ServiceInput input) => store.Change(c =>
    {
        var machine = c.Data.Machine(id);
        var note = (input.Note ?? "").Trim();
        if (note.Length is 0 or > 300) throw new RuleException("machine.note");
        machine.LastService = clock.Now.Day();
        c.Update(machine);
        c.Add(new ServiceRecord { Id = SewingService.Next(c.Data.Services, s => s.Id), MachineId = id, Day = machine.LastService, Note = note, By = c.By });
        c.Note("machine.service", machine.Code, note);
        return View(c.Data, machine, clock.Now.Day());
    });

    internal static IReadOnlyList<Machine> Due(FloorData d, DateOnly today) => [.. d.Machines.Where(m => m.Active && Health(d, m, today).State >= MachineState.Overdue)];

    internal static Health Health(FloorData d, Machine m, DateOnly today) => MachineHealth.Assess(m.ServiceEveryDays, m.LastService,
        d.Stoppages.Where(s => s.MachineId == m.Id).Select(s => new Breakdown(s.From.Day(), (int)SewingService.Minutes(d, s, s.To ?? s.From))), today);

    private static void Check(FloorData d, MachineInput input)
    {
        d.Line(input.LineId);
        if (!SewingService.MachineKinds.Contains(input.Kind) || input.Kind == "manual") throw new RuleException("machine.kind");
        if (input.ServiceEveryDays is < 1 or > 730) throw new RuleException("machine.interval");
    }

    private static MachineView View(FloorData d, Machine m, DateOnly today)
    {
        var h = Health(d, m, today);
        return new(m.Id, m.Code, m.Kind, m.LineId, d.Line(m.LineId).Name, m.ServiceEveryDays, m.LastService, h.ServiceOn, h.State, h.Breakdowns, h.LostMinutes, h.DaysBetweenBreakdowns, m.Active,
            [.. d.Services.Where(s => s.MachineId == m.Id).OrderByDescending(s => s.Id).Take(10).Select(s => new ServiceView(s.Day, s.Note, s.By))]);
    }
}
