using System.Security.Claims;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Api.Live;
using GarmentsFloor.Api.Services;
using GarmentsFloor.Domain;
using Microsoft.AspNetCore.Authentication;

namespace GarmentsFloor.Api;

public sealed record LoginInput(string Email, string Password);
public sealed record Me(string Email, Text Name, Role Role, string Factory);
public sealed record Status(bool Demo, bool NeedsSetup);
public sealed record StopInput(string Reason, int? MachineId);
public sealed record PresentInput(bool Present);
public sealed record ShipDateInput(DateOnly ShipOn);

/// <summary>Who may do what. Staff may read the floor; pay, people and the activity list are kept closer.</summary>
public static class Can
{
    public const string Staff = nameof(Staff), Buy = nameof(Buy), Cut = nameof(Cut), Sew = nameof(Sew), Inspect = nameof(Inspect), Pack = nameof(Pack), Pay = nameof(Pay), Manage = nameof(Manage), Maintain = nameof(Maintain);

    public static readonly IReadOnlyDictionary<string, Role[]> Roles = new Dictionary<string, Role[]>
    {
        [Staff] = [Role.Manager, Role.Cutting, Role.Supervisor, Role.Quality, Role.Accounts],
        [Buy] = [Role.Buyer],
        [Manage] = [Role.Manager],
        [Cut] = [Role.Manager, Role.Cutting],
        [Sew] = [Role.Manager, Role.Supervisor],
        [Maintain] = [Role.Manager, Role.Supervisor],
        [Inspect] = [Role.Manager, Role.Quality],
        [Pack] = [Role.Manager, Role.Supervisor],
        [Pay] = [Role.Manager, Role.Accounts],
    };
}

public static class Endpoints
{
    public static void MapFloor(this WebApplication app)
    {
        MapAccounts(app.MapGroup("/api"));
        var api = app.MapGroup("/api").RequireAuthorization(Can.Staff);
        MapSewing(api);
        MapOrders(api);
        MapQuality(api);
        MapManagement(api);

        var portal = app.MapGroup("/api/portal").RequireAuthorization(Can.Buy);
        portal.MapGet("/orders", (ClaimsPrincipal who, FloorStore store, PortalService s) => s.Orders(BuyerOf(who, store)));
        portal.MapGet("/orders/{id:int}", (int id, ClaimsPrincipal who, FloorStore store, PortalService s) => s.Order(BuyerOf(who, store), id));
    }

    /// <summary>Always read from the account itself, never from anything the browser sends.</summary>
    private static string BuyerOf(ClaimsPrincipal who, FloorStore store) => Session.Current(who, store)?.Buyer ?? throw new NotFoundException("order");
    private static Me Self(User u, FloorStore store) => new(u.Email, u.Name, u.Role, store.Use(d => d.Settings.Name));

    private static void MapAccounts(RouteGroupBuilder api)
    {
        api.MapGet("/status", (AdminService admin, DemoMode demo) => new Status(demo.On, admin.NeedsSetup()));
        api.MapPost("/setup", async (SetupInput input, AdminService admin, FloorStore store, HttpContext http) =>
        {
            var user = admin.SetUp(input);
            await Session.SignIn(http, user);
            return Self(user, store);
        }).RequireRateLimiting("login");
        api.MapPost("/auth/login", async (LoginInput input, FloorStore store, HttpContext http) =>
        {
            var user = store.Use(d => d.Users.Find(u => u.Active && u.Email.Equals(input.Email?.Trim(), StringComparison.OrdinalIgnoreCase)));
            if (!Passwords.Verify(user, input.Password ?? "")) throw new RuleException("login.wrong");
            await Session.SignIn(http, user!);
            return Self(user!, store);
        }).RequireRateLimiting("login");
        api.MapPost("/auth/logout", async (HttpContext http) => { await http.SignOutAsync(); return Results.NoContent(); });
        // Asked on every page load, so "nobody" is an answer here and not an error.
        api.MapGet("/auth/me", (ClaimsPrincipal who, FloorStore store) => Session.Current(who, store) is { } u ? Self(u, store) : null);
        api.MapPost("/auth/password", async (PasswordInput input, ClaimsPrincipal who, AdminService admin, HttpContext http) =>
        {
            await Session.SignIn(http, admin.ChangePassword(who.FindFirstValue(ClaimTypes.Email)!, input));
            return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting("login");
    }

    private static void MapSewing(RouteGroupBuilder api)
    {
        api.MapGet("/overview", (OverviewService s) => s.Get());
        api.MapGet("/search", (string? q, OverviewService s) => s.Search(q));
        api.MapGet("/floor", (SewingService s) => s.Floor());
        api.MapGet("/lines/{id:int}", (int id, SewingService s) => s.Line(id));
        api.MapGet("/lines/{id:int}/offline", (int id, SewingService s) => s.Offline(id));
        api.MapGet("/lines/{id:int}/rebalance", (int id, SewingService s) => s.Rebalance(id));
        api.MapPost("/lines/{id:int}/seats", async (int id, SeatInput[] input, SewingService s, FloorNews news) => { await news.Line(s.Seat(id, input)); return s.Line(id); }).RequireAuthorization(Can.Sew);
        api.MapPost("/lines/{id:int}/next", async (int id, SewingService s, FloorNews news) => { await news.Line(s.StartNext(id)); await news.Orders(); return s.Line(id); }).RequireAuthorization(Can.Sew);
        api.MapPost("/lines/{id:int}/stop", async (int id, StopInput input, SewingService s, FloorNews news) => { await news.Line(s.Stop(id, input.Reason, input.MachineId)); await news.Machines(); return s.Line(id); }).RequireAuthorization(Can.Sew);
        api.MapPost("/lines/{id:int}/resume", async (int id, SewingService s, FloorNews news) => { await news.Line(s.Resume(id)); await news.Machines(); return s.Line(id); }).RequireAuthorization(Can.Sew);
        api.MapPut("/operators/{id:int}/present", async (int id, PresentInput input, SewingService s, FloorNews news) => { var line = s.SetPresent(id, input.Present); await news.Line(line); return s.Line(line); }).RequireAuthorization(Can.Sew);
        api.MapGet("/bundles/{code}", (string code, SewingService s) => s.Bundle(code));
        api.MapPost("/bundles/{code}/scans", async (string code, ScanInput input, SewingService s, FloorNews news) => { var (bundle, line) = s.Scan(code, input); await news.Line(line); return bundle; }).RequireAuthorization(Can.Sew);
        api.MapPost("/scans/sync", async (QueuedScan[] input, SewingService s, FloorNews news) =>
        {
            var (outcomes, lines) = s.Sync(input);
            foreach (var line in lines) await news.Line(line);
            return outcomes;
        }).RequireAuthorization(Can.Sew);
    }

    private static void MapOrders(RouteGroupBuilder api)
    {
        api.MapGet("/orders", (OrderService s) => s.List());
        api.MapGet("/orders/{id:int}", (int id, OrderService s) => s.Get(id));
        api.MapPost("/orders", async (OrderInput input, OrderService s, FloorNews news) => { var o = s.Create(input); await news.Orders(); return o; }).RequireAuthorization(Can.Manage);
        api.MapPut("/orders/{id:int}/ship-date", async (int id, ShipDateInput input, OrderService s, FloorNews news) => { var o = s.SetShipDate(id, input.ShipOn); await news.Orders(); return o; }).RequireAuthorization(Can.Manage);
        api.MapPost("/orders/{id:int}/plan", async (int id, PlanInput input, OrderService s, FloorNews news) => { var o = s.Plan(id, input); await news.Orders(); return o; }).RequireAuthorization(Can.Cut);
        api.MapPost("/orders/{id:int}/lays/{lay:int}/cut", async (int id, int lay, CutInput input, OrderService s, FloorNews news) => { var o = s.Cut(id, lay, input); await news.Orders(); return o; }).RequireAuthorization(Can.Cut);
        api.MapGet("/orders/{id:int}/lays/{lay:int}/tickets", (int id, int lay, OrderService s) => s.Tickets(id, lay));
        api.MapPost("/orders/{id:int}/stages", async (int id, StageInput input, OrderService s, FloorNews news) => { var o = s.Move(id, input); await news.Orders(); return o; }).RequireAuthorization(Can.Pack);
        api.MapGet("/planning", (PlanningService s) => s.Board());
        api.MapPost("/planning/preview", (QueueInput[] input, PlanningService s) => s.Preview(input));
        api.MapPut("/planning", async (QueueInput[] input, PlanningService s, FloorNews news) => { var board = s.Save(input); await news.Orders(); return board; }).RequireAuthorization(Can.Manage);
    }

    private static void MapQuality(RouteGroupBuilder api)
    {
        api.MapGet("/quality", (QualityService s, int days = 7) => s.Summary(days));
        api.MapPost("/defects", async (DefectInput input, QualityService s, FloorNews news) => { var x = s.Record(input); await news.Quality(); return x; }).RequireAuthorization(Can.Inspect);
        api.MapPost("/defects/{id:int}/rework", async (int id, QualityService s, FloorNews news) => { var x = s.Rework(id); await news.Quality(); return x; }).RequireAuthorization(Can.Inspect);
        api.MapGet("/inspections/plan", (int lot) => QualityService.PlanFor(lot));
        api.MapPost("/inspections", async (InspectionInput input, QualityService s, FloorNews news) => { var i = s.Inspect(input); await news.Quality(); return i; }).RequireAuthorization(Can.Inspect);
        api.MapGet("/machines", (MaintenanceService s) => s.List());
        api.MapPost("/machines", async (MachineInput input, MaintenanceService s, FloorNews news) => { var m = s.Add(input); await news.Machines(); return m; }).RequireAuthorization(Can.Manage);
        api.MapPut("/machines/{id:int}", async (int id, MachineInput input, MaintenanceService s, FloorNews news) => { var m = s.Update(id, input); await news.Machines(); return m; }).RequireAuthorization(Can.Manage);
        api.MapPost("/machines/{id:int}/service", async (int id, ServiceInput input, MaintenanceService s, FloorNews news) => { var m = s.Service(id, input); await news.Machines(); return m; }).RequireAuthorization(Can.Maintain);
    }

    private static void MapManagement(RouteGroupBuilder api)
    {
        api.MapGet("/alerts", (ClaimsPrincipal who, AlertService s) => s.List(who.RoleOf()));
        api.MapPost("/alerts/{id:int}/seen", async (int id, ClaimsPrincipal who, AlertService s, FloorNews news) => { var a = s.See(id, who.RoleOf()); await news.Alerts(); return a; });
        api.MapGet("/alert-rules", (AlertService s) => s.Rules()).RequireAuthorization(Can.Manage);
        api.MapPut("/alert-rules", (RuleView input, AlertService s) => s.SaveRule(input)).RequireAuthorization(Can.Manage);

        api.MapGet("/styles", (AdminService s) => s.Styles());
        api.MapGet("/styles/{id:int}/balance", (int id, int operators, StyleService s) => s.Balance(id, operators));
        api.MapPost("/styles", (StyleInput input, AdminService s) => s.SaveStyle(null, input)).RequireAuthorization(Can.Manage);
        api.MapPut("/styles/{id:int}", (int id, StyleInput input, AdminService s) => s.SaveStyle(id, input)).RequireAuthorization(Can.Manage);
        api.MapGet("/pay/{year:int}/{month:int}", (int year, int month, PayService s) => s.Month(year, month)).RequireAuthorization(Can.Pay);

        var admin = api.MapGroup("/admin").RequireAuthorization(Can.Manage);
        admin.MapGet("/users", (AdminService s) => s.Users());
        admin.MapPost("/users", (UserInput input, AdminService s) => s.AddUser(input));
        admin.MapPut("/users/{id:int}", (int id, UserInput input, AdminService s) => s.UpdateUser(id, input));
        admin.MapGet("/operators", (AdminService s) => s.Operators());
        admin.MapPost("/operators", async (OperatorInput input, AdminService s, FloorNews news) => { var o = s.AddOperator(input); await news.Line(o.LineId); return o; });
        admin.MapPut("/operators/{id:int}", async (int id, OperatorInput input, AdminService s, FloorNews news) => { var o = s.UpdateOperator(id, input); await news.Orders(); return o; });
        admin.MapGet("/lines", (AdminService s) => s.Lines());
        admin.MapPost("/lines", async (LineInput input, AdminService s, FloorNews news) => { var l = s.SaveLine(null, input); await news.Orders(); return l; });
        admin.MapPut("/lines/{id:int}", async (int id, LineInput input, AdminService s, FloorNews news) => { var l = s.SaveLine(id, input); await news.Line(id); return l; });
        admin.MapGet("/settings", (AdminService s) => s.Settings());
        admin.MapPut("/settings", async (SettingsInput input, AdminService s, FloorNews news) => { var x = s.SaveSettings(input); await news.Orders(); return x; });
        admin.MapGet("/audit", (string? by, string? area, long? before, AdminService s) => s.Audit(by, area, before));
    }
}
