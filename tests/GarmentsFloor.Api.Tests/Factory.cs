using System.Net.Http.Json;
using System.Text.Json.Nodes;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Api.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GarmentsFloor.Api.Tests;

/// <summary>The real app on a free port, with the clock standing still at 14:20 and no invented operators.</summary>
internal sealed class Factory : IAsyncDisposable
{
    private sealed class StoppedClock(DateTimeOffset at) : IFloorClock { public DateTimeOffset Now => at; }

    public required WebApplication App { get; init; }
    public required string Url { get; init; }
    public FloorData Data => App.Services.GetRequiredService<DemoData>().Data;

    public static async Task<Factory> Open()
    {
        var app = FloorApp.Build(["--urls", "http://127.0.0.1:0", "--Demo:Live=false"], b =>
        {
            b.Logging.ClearProviders();
            b.Services.AddSingleton<IFloorClock>(s => new StoppedClock(s.GetRequiredService<DemoData>().Start));
        });
        await app.StartAsync();
        return new() { App = app, Url = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First() };
    }

    public HttpClient Visitor() => new() { BaseAddress = new(Url) };

    public async Task<HttpClient> As(string who)
    {
        var client = Visitor();
        var reply = await client.PostAsJsonAsync("/api/auth/login", new { email = $"{who}@garments.demo", password = DemoData.Password });
        reply.EnsureSuccessStatusCode();
        return client;
    }

    public ValueTask DisposeAsync() => App.DisposeAsync();
}

internal static class Http
{
    public static async Task<JsonNode> Get(this HttpClient client, string url) => (await client.GetFromJsonAsync<JsonNode>(url))!;

    public static async Task<(int Status, JsonNode? Body)> Post(this HttpClient client, string url, object? body = null)
    {
        var reply = await client.PostAsJsonAsync(url, body ?? new { });
        var text = await reply.Content.ReadAsStringAsync();
        return ((int)reply.StatusCode, text.Length > 0 ? JsonNode.Parse(text) : null);
    }

    public static string Code(this JsonNode? body) => body!["code"]!.GetValue<string>();
    public static int Int(this JsonNode node, string name) => node[name]!.GetValue<int>();
}
