using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Api.Live;
using GarmentsFloor.Api.Services;
using GarmentsFloor.Domain;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace GarmentsFloor.Api;

/// <summary>Opens the place the rows are kept. In a demo it must start from exactly these rows, otherwise from what it has.</summary>
public delegate IFloorDatabase OpenDatabase(IConfiguration config, IReadOnlyList<IRow>? demoRows, IReadOnlyList<IRow> firstRows);

/// <summary>Builds the web app. The host with SQL Server and the tests build the same one.</summary>
public static class FloorApp
{
    public static WebApplication Build(string[] args, OpenDatabase? open = null, Action<WebApplicationBuilder>? change = null, WebApplicationOptions? options = null)
    {
        var builder = WebApplication.CreateBuilder(options ?? new() { Args = args });
        var (services, config) = (builder.Services, builder.Configuration);
        var isDemo = config.GetValue("Demo:On", open is null);

        var demo = isDemo ? new DemoData(DateTimeOffset.UtcNow.Day()) : null;
        services.AddSingleton(new DemoMode(isDemo));
        services.AddSingleton(_ => (open ?? InMemory)(config, demo?.Rows, FirstRows()));
        services.AddSingleton<IFloorClock>(_ => demo is null ? new WallClock() : new DemoClock(demo.Start, demo.End, config.GetValue("Demo:Speed", 6.0)));
        services.AddHttpContextAccessor().AddSingleton<IActor, HttpActor>().AddSingleton<FloorStore>();
        services.AddSingleton<SewingService>().AddSingleton<OrderService>().AddSingleton<QualityService>().AddSingleton<PayService>().AddSingleton<StyleService>().AddSingleton<OverviewService>()
            .AddSingleton<PlanningService>().AddSingleton<MaintenanceService>().AddSingleton<AlertService>().AddSingleton<AdminService>().AddSingleton<PortalService>().AddSingleton<FloorNews>();
        if (demo is not null && config.GetValue("Demo:Live", true)) services.AddSingleton(demo).AddHostedService<DemoFloor>();
        if (config.GetValue("Alerts:On", true)) services.AddHostedService<AlertWatch>();

        services.AddSignalR();
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
        {
            o.Cookie.Name = "floor";
            o.Cookie.HttpOnly = true;
            // Strict keeps other sites from sending requests in the user's name.
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.ExpireTimeSpan = TimeSpan.FromHours(12);
            // This is an API: answer with a status code instead of sending the browser to a login page.
            o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
            o.Events.OnValidatePrincipal = Session.Validate;
        });
        var policies = services.AddAuthorizationBuilder();
        foreach (var (name, roles) in Can.Roles) policies.AddPolicy(name, p => p.RequireRole(roles.Select(r => r.ToString())));
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "", _ => new() { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
        });
        change?.Invoke(builder);

        var app = builder.Build();
        app.Use(async (http, next) =>
        {
            var headers = http.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "same-origin";
            headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; connect-src 'self' ws: wss:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
            // File names under /assets change with their content. Everything else must be asked for again.
            if (http.Request.Path.StartsWithSegments("/assets")) headers.CacheControl = "public, max-age=31536000, immutable";
            else if (!http.Request.Path.StartsWithSegments("/shots")) headers.CacheControl = "no-cache";
            try { await next(); }
            // Codes, not sentences: the browser turns them into English or Bangla.
            catch (RuleException e) when (!http.Response.HasStarted) { await Fail(http, StatusCodes.Status422UnprocessableEntity, e.Code, e.Values); }
            catch (NotFoundException e) when (!http.Response.HasStarted) { await Fail(http, StatusCodes.Status404NotFound, $"notFound.{e.What}", []); }
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapFloor();
        app.MapHub<FloorHub>("/hub");
        // Reads the store, so a server that lost its database does not call itself healthy.
        app.MapGet("/health", (FloorStore store) => store.Use(d => d.Settings.Id == 1) ? "ok" : "");
        app.Map("/api/{**rest}", () => Results.NotFound());
        app.MapFallbackToFile("index.html");
        return app;
    }

    /// <summary>What every new factory starts with: working hours and the alert rules.</summary>
    private static IReadOnlyList<IRow> FirstRows() =>
        [new FactorySettings(), .. AlertService.Defaults.Select(r => new AlertRule { Kind = r.Kind, Limit = r.Limit, EscalateAfter = r.EscalateAfter })];

    private static MemoryDatabase InMemory(IConfiguration config, IReadOnlyList<IRow>? demoRows, IReadOnlyList<IRow> firstRows) => new(demoRows ?? firstRows);

    private static Task Fail(HttpContext http, int status, string code, IReadOnlyList<object> values)
    {
        http.Response.StatusCode = status;
        return http.Response.WriteAsJsonAsync(new { code, values = values.Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)) });
    }
}
