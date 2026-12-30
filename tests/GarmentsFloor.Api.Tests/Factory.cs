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

/// <summary>A clock that only moves when a test moves it.</summary>
internal sealed class TestClock : IFloorClock
{
    public DateTimeOffset Now { get; set; }
}

/// <summary>The real app on a free port, at 14:20 on a working day, with no invented operators and no timers.</summary>
internal sealed partial class Factory : IAsyncDisposable
{
    /// <summary>Set by the SQL Server tests, which run every test in this project against a real database.</summary>
    private static OpenDatabase? Database { get; set; }

    public required WebApplication App { get; init; }
    public required string Url { get; init; }
    public required TestClock Clock { get; init; }
    public T Get<T>() where T : notnull => App.Services.GetRequiredService<T>();
    /// <summary>The factory as the app sees it. Nothing else runs during a test, so looking is safe.</summary>
    public FloorData Data => Get<FloorStore>().Use(d => d);

    static partial void Prepare();

    public static async Task<Factory> Open(bool demo = true)
    {
        Prepare();
        var clock = new TestClock();
        var app = FloorApp.Build(["--urls", "http://127.0.0.1:0", "--Demo:Live=false", "--Alerts:On=false", $"--Demo:On={demo}"], Database, b =>
        {
            b.Logging.ClearProviders();
            b.Services.AddSingleton<IFloorClock>(clock);
        });
        clock.Now = new DemoData(DateTimeOffset.UtcNow.Day()).Start;
        await app.StartAsync();
        return new() { App = app, Clock = clock, Url = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First() };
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

    public static Task<(int Status, JsonNode? Body)> Post(this HttpClient client, string url, object? body = null) => client.Send(HttpMethod.Post, url, body);
    public static Task<(int Status, JsonNode? Body)> Put(this HttpClient client, string url, object? body = null) => client.Send(HttpMethod.Put, url, body);

    private static async Task<(int Status, JsonNode? Body)> Send(this HttpClient client, HttpMethod method, string url, object? body)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body ?? new { }) };
        var reply = await client.SendAsync(request);
        var text = await reply.Content.ReadAsStringAsync();
        return ((int)reply.StatusCode, text.Length > 0 ? JsonNode.Parse(text) : null);
    }

    public static async Task<int> Status(this HttpClient client, string url) => (int)(await client.GetAsync(url)).StatusCode;
    public static string Code(this JsonNode? body) => body!["code"]!.GetValue<string>();
    public static int Int(this JsonNode node, string name) => node[name]!.GetValue<int>();
}
