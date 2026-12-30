using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GarmentsFloor.Api;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Api.Live;
using GarmentsFloor.Api.Services;
using GarmentsFloor.Domain;
using Microsoft.AspNetCore.Authentication.Cookies;

await FloorApp.Build(args).RunAsync();

/// <summary>Builds the web app. The tests build the same one with a clock of their own.</summary>
internal static class FloorApp
{
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? change = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        var services = builder.Services;

        var demo = new DemoData(DateTimeOffset.UtcNow.Day());
        services.AddSingleton(demo).AddSingleton(new FloorStore(demo.Data));
        services.AddSingleton<IFloorClock>(new DemoClock(demo.Start, demo.End, builder.Configuration.GetValue("Demo:Speed", 6.0)));
        services.AddSingleton<SewingService>().AddSingleton<OrderService>().AddSingleton<QualityService>().AddSingleton<PayService>().AddSingleton<StyleService>().AddSingleton<OverviewService>().AddSingleton<FloorNews>();
        if (builder.Configuration.GetValue("Demo:Live", true)) services.AddHostedService<DemoFloor>();

        services.AddSignalR();
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase)));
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
            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.XFrameOptions = "DENY";
            http.Response.Headers["Referrer-Policy"] = "same-origin";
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
        app.MapGet("/health", () => "ok");
        app.Map("/api/{**rest}", () => Results.NotFound());
        app.MapFallbackToFile("index.html");
        return app;
    }

    private static Task Fail(HttpContext http, int status, string code, IReadOnlyList<object> values)
    {
        http.Response.StatusCode = status;
        return http.Response.WriteAsJsonAsync(new { code, values = values.Select(v => v.ToString()) });
    }
}
