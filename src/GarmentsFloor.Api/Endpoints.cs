using System.Security.Claims;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Api.Live;
using GarmentsFloor.Api.Services;
using GarmentsFloor.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace GarmentsFloor.Api;

public sealed record LoginInput(string Email, string Password);
public sealed record Me(string Email, Text Name, Role Role);
public sealed record StopInput(string Reason);
public sealed record PresentInput(bool Present);

/// <summary>Who may change what. Reading the floor is open to everyone signed in; pay is not.</summary>
public static class Can
{
    public const string Cut = nameof(Cut), Sew = nameof(Sew), Inspect = nameof(Inspect), Pack = nameof(Pack), Pay = nameof(Pay), Order = nameof(Order);

    public static readonly IReadOnlyDictionary<string, Role[]> Roles = new Dictionary<string, Role[]>
    {
        [Order] = [Role.Manager],
        [Cut] = [Role.Manager, Role.Cutting],
        [Sew] = [Role.Manager, Role.Supervisor],
        [Inspect] = [Role.Manager, Role.Quality],
        [Pack] = [Role.Manager, Role.Supervisor],
        [Pay] = [Role.Manager, Role.Accounts],
    };
}

public static class Endpoints
{
    public static void MapFloor(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapPost("/auth/login", async (LoginInput input, FloorStore store, HttpContext http) =>
        {
            var user = store.Use(d => d.Users.Find(u => u.Email.Equals(input.Email?.Trim(), StringComparison.OrdinalIgnoreCase)));
            if (!Passwords.Verify(user, input.Password ?? "")) throw new RuleException("login.wrong");
            var identity = new ClaimsIdentity([new(ClaimTypes.Email, user!.Email), new(ClaimTypes.Name, user.Name.En), new(ClaimTypes.Role, user.Role.ToString())], CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(new ClaimsPrincipal(identity));
            return new Me(user.Email, user.Name, user.Role);
        }).AllowAnonymous().RequireRateLimiting("login");
        api.MapPost("/auth/logout", async (HttpContext http) => { await http.SignOutAsync(); return Results.NoContent(); });
        // Asked on every page load, so "nobody" is an answer here and not an error.
        api.MapGet("/auth/me", (ClaimsPrincipal who, FloorStore store) => store.Use(d => d.Users.Find(u => u.Email == who.FindFirstValue(ClaimTypes.Email))) is { } u ? new Me(u.Email, u.Name, u.Role) : null).AllowAnonymous();

        api.MapGet("/overview", (OverviewService s) => s.Get());
        api.MapGet("/search", (string? q, OverviewService s) => s.Search(q));
        api.MapGet("/floor", (SewingService s) => s.Floor());
        api.MapGet("/lines/{id:int}", (int id, SewingService s) => s.Line(id));
        api.MapPost("/lines/{id:int}/stop", async (int id, StopInput input, SewingService s, FloorNews news) => { await news.Line(s.Stop(id, input.Reason)); return s.Line(id); }).RequireAuthorization(Can.Sew);
        api.MapPost("/lines/{id:int}/resume", async (int id, SewingService s, FloorNews news) => { await news.Line(s.Resume(id)); return s.Line(id); }).RequireAuthorization(Can.Sew);
        api.MapPut("/operators/{id:int}/present", async (int id, PresentInput input, SewingService s, FloorNews news) => { var line = s.SetPresent(id, input.Present); await news.Line(line); return s.Line(line); }).RequireAuthorization(Can.Sew);
        api.MapGet("/bundles/{code}", (string code, SewingService s) => s.Bundle(code));
        api.MapPost("/bundles/{code}/scans", async (string code, ScanInput input, SewingService s, FloorNews news) => { var (bundle, line) = s.Scan(code, input); await news.Line(line); return bundle; }).RequireAuthorization(Can.Sew);

        api.MapGet("/orders", (OrderService s) => s.List());
        api.MapGet("/orders/{id:int}", (int id, OrderService s) => s.Get(id));
        api.MapPost("/orders", async (OrderInput input, OrderService s, FloorNews news) => { var o = s.Create(input); await news.Orders(); return o; }).RequireAuthorization(Can.Order);
        api.MapPost("/orders/{id:int}/plan", async (int id, PlanInput input, OrderService s, FloorNews news) => { var o = s.Plan(id, input); await news.Orders(); return o; }).RequireAuthorization(Can.Cut);
        api.MapPost("/orders/{id:int}/lays/{lay:int}/cut", async (int id, int lay, CutInput input, OrderService s, FloorNews news) => { var o = s.Cut(id, lay, input); await news.Orders(); return o; }).RequireAuthorization(Can.Cut);
        api.MapGet("/orders/{id:int}/lays/{lay:int}/tickets", (int id, int lay, OrderService s) => s.Tickets(id, lay));
        api.MapPost("/orders/{id:int}/stages", async (int id, StageInput input, OrderService s, FloorNews news) => { var o = s.Move(id, input); await news.Orders(); return o; }).RequireAuthorization(Can.Pack);

        api.MapGet("/quality", (QualityService s, int days = 7) => s.Summary(days));
        api.MapPost("/defects", async (DefectInput input, QualityService s, FloorNews news) => { var x = s.Record(input); await news.Quality(); return x; }).RequireAuthorization(Can.Inspect);
        api.MapPost("/defects/{id:int}/rework", async (int id, QualityService s, FloorNews news) => { var x = s.Rework(id); await news.Quality(); return x; }).RequireAuthorization(Can.Inspect);
        api.MapGet("/inspections/plan", (int lot) => QualityService.PlanFor(lot));
        api.MapPost("/inspections", async (InspectionInput input, QualityService s, FloorNews news, ClaimsPrincipal who) => { var i = s.Inspect(input, who.Identity!.Name!); await news.Quality(); return i; }).RequireAuthorization(Can.Inspect);

        api.MapGet("/styles", (StyleService s) => s.List());
        api.MapGet("/styles/{id:int}/balance", (int id, int operators, StyleService s) => s.Balance(id, operators));
        api.MapGet("/pay/{year:int}/{month:int}", (int year, int month, PayService s) => s.Month(year, month)).RequireAuthorization(Can.Pay);
    }
}
