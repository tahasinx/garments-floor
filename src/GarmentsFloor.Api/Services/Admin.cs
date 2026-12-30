using System.Text.RegularExpressions;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain;

namespace GarmentsFloor.Api.Services;

public sealed record UserView(int Id, string Email, Text Name, Role Role, string? Buyer, bool Active);
public sealed record UserInput(string Email, Text Name, Role Role, string? Buyer, bool Active, string? Password);
public sealed record SetupInput(string FactoryName, string Email, string Name, string Password);
public sealed record PasswordInput(string Current, string Next);
public sealed record OperatorView(int Id, string Code, Text Name, int LineId, long MonthlyWage, IReadOnlyList<string> Machines, IReadOnlyList<string> Worked, bool Active);
public sealed record OperatorInput(string Code, Text Name, int LineId, long MonthlyWage, IReadOnlyList<string> Machines, bool Active = true);
public sealed record LineSettings(int Id, Text Name, decimal TargetEfficiency, int People);
public sealed record LineInput(Text Name, decimal TargetEfficiency);
public sealed record StyleInput(string Code, Text Name, IReadOnlyList<StyleOperation> Operations);
public sealed record StyleView(int Id, string Code, Text Name, IReadOnlyList<StyleOperation> Operations, decimal Smv, bool InUse);
public sealed record SettingsInput(string Name, TimeOnly Start, TimeOnly BreakFrom, TimeOnly BreakTo, TimeOnly End, DayOfWeek WeeklyHoliday, IReadOnlyList<DateOnly> Holidays);
public sealed record AuditView(long Id, DateTimeOffset At, string By, string Action, string Subject, IReadOnlyList<string> Values);
public sealed record AuditPage(IReadOnlyList<AuditView> Rows, IReadOnlyList<string> People, long? Older);

/// <summary>True in the demo, where the shared accounts must keep working for the next visitor.</summary>
public sealed record DemoMode(bool On);

/// <summary>Everything a manager sets up: people, lines, styles and working hours.</summary>
public sealed partial class AdminService(FloorStore store, DemoMode demo)
{
    private const int PageSize = 50, ShortestPassword = 10;

    public bool NeedsSetup() => store.Use(d => d.Users.Count == 0);

    /// <summary>The first person to open an empty factory becomes its manager. After that this door is closed.</summary>
    public User SetUp(SetupInput input) => store.Change(c =>
    {
        if (c.Data.Users.Count > 0) throw new RuleException("setup.done");
        if (string.IsNullOrWhiteSpace(input.FactoryName) || string.IsNullOrWhiteSpace(input.Name)) throw new RuleException("setup.required");
        var user = NewUser(c.Data, input.Email, new(input.Name.Trim(), input.Name.Trim()), Role.Manager, null, input.Password);
        c.Data.Settings.Name = input.FactoryName.Trim();
        c.Update(c.Data.Settings);
        c.Add(user);
        c.Note("factory.setup", input.FactoryName.Trim());
        return user;
    });

    public IReadOnlyList<UserView> Users() => store.Use(d => d.Users.Select(View).ToList());

    public UserView AddUser(UserInput input) => store.Change(c =>
    {
        CheckName(input.Name);
        var user = NewUser(c.Data, input.Email, input.Name, input.Role, BuyerOf(c.Data, input), input.Password ?? "");
        c.Add(user);
        c.Note("user.add", user.Email, user.Role);
        return View(user);
    });

    public UserView UpdateUser(int id, UserInput input) => store.Change(c =>
    {
        var user = c.Data.Users.Find(u => u.Id == id) ?? throw new NotFoundException("user");
        if (demo.On) throw new RuleException("user.demo");
        CheckName(input.Name);
        var buyer = BuyerOf(c.Data, input);
        var losesManager = user is { Role: Role.Manager, Active: true } && (input.Role != Role.Manager || !input.Active);
        if (losesManager && c.Data.Users.Count(u => u is { Role: Role.Manager, Active: true }) == 1) throw new RuleException("user.lastManager");
        if (!string.IsNullOrEmpty(input.Password)) { CheckPassword(input.Password); user.PasswordHash = Passwords.Hash(user, input.Password); user.Stamp = Guid.NewGuid(); }
        if (user.Role != input.Role || user.Active != input.Active || user.Buyer != buyer) user.Stamp = Guid.NewGuid();
        (user.Name, user.Role, user.Buyer, user.Active) = (input.Name, input.Role, buyer, input.Active);
        c.Update(user);
        c.Note("user.change", user.Email, user.Role, user.Active);
        return View(user);
    });

    public User ChangePassword(string email, PasswordInput input) => store.Change(c =>
    {
        var user = c.Data.Users.Find(u => u.Email == email) ?? throw new NotFoundException("user");
        if (demo.On) throw new RuleException("user.demo");
        if (!Passwords.Verify(user, input.Current ?? "")) throw new RuleException("user.currentPassword");
        CheckPassword(input.Next);
        user.PasswordHash = Passwords.Hash(user, input.Next);
        user.Stamp = Guid.NewGuid();
        c.Update(user);
        c.Note("user.password", user.Email);
        return user;
    });

    public IReadOnlyList<OperatorView> Operators() => store.Use(d => d.Operators.OrderBy(o => o.LineId).ThenBy(o => o.Code, StringComparer.Ordinal).Select(o => View(d, o)).ToList());

    public OperatorView AddOperator(OperatorInput input) => store.Change(c =>
    {
        var code = (input.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length is 0 or > 20) throw new RuleException("operator.code");
        if (c.Data.Operators.Exists(o => o.Code == code)) throw new RuleException("operator.codeTaken", code);
        Check(c.Data, input);
        var person = c.Add(new Operator { Id = SewingService.Next(c.Data.Operators, o => o.Id), Code = code, Name = input.Name, LineId = input.LineId, MonthlyWage = input.MonthlyWage, Machines = input.Machines });
        c.Note("operator.add", code, input.Name.En);
        return View(c.Data, person);
    });

    public OperatorView UpdateOperator(int id, OperatorInput input) => store.Change(c =>
    {
        var person = c.Data.Operator(id);
        Check(c.Data, input);
        // A seat is a place on one line. It does not move along.
        if (person.LineId != input.LineId) person.Seat = null;
        (person.Name, person.LineId, person.MonthlyWage, person.Machines, person.Active) = (input.Name, input.LineId, input.MonthlyWage, input.Machines, input.Active);
        c.Update(person);
        c.Note("operator.change", person.Code);
        return View(c.Data, person);
    });

    public IReadOnlyList<LineSettings> Lines() => store.Use(d => d.Lines.Select(l => View(d, l)).ToList());

    public LineSettings SaveLine(int? id, LineInput input) => store.Change(c =>
    {
        CheckName(input.Name);
        if (input.TargetEfficiency is < 0.1m or > 1.2m) throw new RuleException("line.target");
        var line = id is { } known ? c.Data.Line(known) : new Line { Id = SewingService.Next(c.Data.Lines, l => l.Id), Name = input.Name, TargetEfficiency = input.TargetEfficiency };
        if (id is null) c.Add(line);
        else { (line.Name, line.TargetEfficiency) = (input.Name, input.TargetEfficiency); c.Update(line); }
        c.Note(id is null ? "line.add" : "line.change", line.Name.En);
        return View(c.Data, line);
    });

    public IReadOnlyList<StyleView> Styles() => store.Use(d => d.Styles.Select(s => View(d, s)).ToList());

    public StyleView SaveStyle(int? id, StyleInput input) => store.Change(c =>
    {
        var d = c.Data;
        CheckName(input.Name);
        var code = (input.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length is 0 or > 30) throw new RuleException("style.code");
        if (d.Styles.Exists(s => s.Code == code && s.Id != id)) throw new RuleException("style.codeTaken", code);
        if (input.Operations is not { Count: > 0 and <= 60 }) throw new RuleException("line.noOperations");
        var steps = input.Operations.Select((o, i) => o with { Sequence = (i + 1) * 10 }).ToList();
        foreach (var step in steps)
        {
            CheckName(step.Name);
            if (step.Smv is <= 0 or > 60 || step.PaisaPerDozen is < 0 or > 1_000_000 || !SewingService.MachineKinds.Contains(step.Machine)) throw new RuleException("style.step", step.Name.En);
        }
        var style = id is { } known ? d.Style(known) : null;
        // Bundles already printed carry the old route, so only names and rates may change once cutting has begun.
        if (style is not null && Cut(d, style) && !steps.Select(s => (s.Sequence, s.Machine)).SequenceEqual(style.Operations.Select(s => (s.Sequence, s.Machine)))) throw new RuleException("style.inUse", style.Code);
        if (style is null) style = c.Add(new Style { Id = SewingService.Next(d.Styles, s => s.Id), Code = code, Name = input.Name, Operations = steps });
        else { (style.Code, style.Name, style.Operations) = (code, input.Name, steps); c.Update(style); }
        c.Note(id is null ? "style.add" : "style.change", code);
        return View(d, style);
    });

    public FactorySettings Settings() => store.Use(d => d.Settings);

    public FactorySettings SaveSettings(SettingsInput input) => store.Change(c =>
    {
        if (!(input.Start < input.BreakFrom && input.BreakFrom <= input.BreakTo && input.BreakTo < input.End)) throw new RuleException("factory.hours");
        var s = c.Data.Settings;
        (s.Name, s.Start, s.BreakFrom, s.BreakTo, s.End, s.WeeklyHoliday, s.Holidays) =
            ((input.Name ?? "").Trim(), input.Start, input.BreakFrom, input.BreakTo, input.End, input.WeeklyHoliday, [.. input.Holidays.Distinct().Order()]);
        c.Update(s);
        c.Note("factory.settings", s.Name);
        return s;
    });

    public AuditPage Audit(string? by, string? area, long? before) => store.Use(d =>
    {
        var rows = d.Audit.Where(a => (string.IsNullOrEmpty(by) || a.By == by) && (string.IsNullOrEmpty(area) || a.Action.StartsWith(area + ".", StringComparison.Ordinal)) && (before is null || a.Id < before))
            .OrderByDescending(a => a.Id).Take(PageSize + 1).ToList();
        return new AuditPage([.. rows.Take(PageSize).Select(a => new AuditView(a.Id, a.At, a.By, a.Action, a.Subject, a.Values))],
            [.. d.Audit.Select(a => a.By).Distinct().Order()], rows.Count > PageSize ? rows[PageSize - 1].Id : null);
    });

    private static bool Cut(FloorData d, Style style) => d.Bundles.Values.Any(b => d.Order(b.OrderId).StyleId == style.Id);
    private static UserView View(User u) => new(u.Id, u.Email, u.Name, u.Role, u.Buyer, u.Active);
    private static OperatorView View(FloorData d, Operator o) => new(o.Id, o.Code, o.Name, o.LineId, o.MonthlyWage, o.Machines, [.. SewingService.Machines(d, o).Order()], o.Active);
    private static LineSettings View(FloorData d, Line l) => new(l.Id, l.Name, l.TargetEfficiency, d.Crew(l.Id).Count());
    private static StyleView View(FloorData d, Style s) => new(s.Id, s.Code, s.Name, s.Operations, s.Smv, Cut(d, s));

    private static User NewUser(FloorData d, string? email, Text name, Role role, string? buyer, string password)
    {
        var address = (email ?? "").Trim().ToLowerInvariant();
        if (!Address().IsMatch(address) || address.Length > 200) throw new RuleException("user.email");
        if (d.Users.Exists(u => u.Email == address)) throw new RuleException("user.emailTaken", address);
        CheckPassword(password);
        var user = new User { Id = SewingService.Next(d.Users, u => u.Id), Email = address, Name = name, Role = role, Buyer = buyer };
        user.PasswordHash = Passwords.Hash(user, password);
        return user;
    }

    private static string? BuyerOf(FloorData d, UserInput input)
    {
        if (input.Role != Role.Buyer) return null;
        return d.Orders.Select(o => o.Buyer).FirstOrDefault(b => b == input.Buyer) ?? throw new RuleException("user.buyer");
    }

    private static void Check(FloorData d, OperatorInput input)
    {
        CheckName(input.Name);
        d.Line(input.LineId);
        if (input.MonthlyWage is < 0 or > 100_000_000) throw new RuleException("operator.wage");
        if (input.Machines.Any(m => !SewingService.MachineKinds.Contains(m))) throw new RuleException("machine.kind");
    }

    private static void CheckName(Text? name)
    {
        if (string.IsNullOrWhiteSpace(name?.En) || name.En.Length > 100 || name.Bn?.Length > 100) throw new RuleException("name.required");
    }

    private static void CheckPassword(string? password)
    {
        if (password is null || password.Length is < ShortestPassword or > 200) throw new RuleException("user.password", ShortestPassword);
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex Address();
}
