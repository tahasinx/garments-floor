using System.Text.Json;
using System.Text.Json.Nodes;
using GarmentsFloor.Api.Data;
using GarmentsFloor.Api.Services;
using GarmentsFloor.Domain;
using Xunit;

namespace GarmentsFloor.Api.Tests;

public class OfflineTests
{
    private static object Scan(Guid id, string code, int sequence, int good, double age = 0, string who = "E101") => new { id, code, operatorCode = who, sequence, good, rejected = 0, ageSeconds = age };

    [Fact]
    public async Task Scans_sent_twice_are_counted_once()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var bundle = f.Data.Bundles.Values.First(b => b.OrderId == 1 && b.LineId is null);
        var id = Guid.NewGuid();
        var batch = new[] { Scan(id, bundle.Code, 10, 5) };
        Assert.Equal("saved", (await client.Post("/api/scans/sync", batch)).Body![0]!["status"]!.ToString());
        Assert.Equal("duplicate", (await client.Post("/api/scans/sync", batch)).Body![0]!["status"]!.ToString());
        Assert.Equal(5, f.Data.Bundle(bundle.Code).Route.Scans.Sum(s => s.Good));
    }

    [Fact]
    public async Task One_bad_scan_does_not_hold_up_the_others_and_they_keep_their_own_time()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var bundle = f.Data.Bundles.Values.First(b => b.OrderId == 1 && b.LineId is null);
        var pieces = bundle.Bundle.Pieces;
        // Sent in the wrong order on purpose: the older scan has to be taken first.
        var reply = await client.Post("/api/scans/sync", new[] { Scan(Guid.NewGuid(), bundle.Code, 20, pieces, 60), Scan(Guid.NewGuid(), bundle.Code, 10, pieces, 600), Scan(Guid.NewGuid(), "B999999", 10, 1), Scan(Guid.NewGuid(), bundle.Code, 10, 1) });
        var results = reply.Body!.AsArray().Select(r => r!["status"]! + ":" + r["error"]).ToArray();
        Assert.Equal(["saved:", "saved:", "refused:notFound.bundle", "refused:scan.tooMany"], results);
        Assert.Equal(f.Clock.Now.AddMinutes(-10), f.Data.Bundle(bundle.Code).Route.Scans[0].At);
    }

    [Fact]
    public async Task A_scan_made_before_the_line_stopped_is_still_accepted()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var bundle = f.Data.Bundles.Values.First(b => b.OrderId == 3 && b.LineId is null);
        var who = f.Data.Crew(3).First().Code;
        // Line 3 has been standing for eight minutes.
        var reply = await client.Post("/api/scans/sync", new[] { Scan(Guid.NewGuid(), bundle.Code, 10, 1, 900, who), Scan(Guid.NewGuid(), bundle.Code, 10, 1, 60, who), Scan(Guid.NewGuid(), bundle.Code, 10, 1, 90 * 3600, who) });
        Assert.Equal(["refused:scan.tooOld", "saved:", "refused:scan.lineStopped"], reply.Body!.AsArray().Select(r => r!["status"]! + ":" + r["error"]).ToArray());
    }

    [Fact]
    public async Task The_offline_pack_holds_open_bundles_and_the_crew()
    {
        await using var f = await Factory.Open();
        var pack = await (await f.As("supervisor")).Get("/api/lines/1/offline");
        Assert.Equal(20, pack["people"]!.AsArray().Count);
        Assert.True(pack["bundles"]!.AsArray().Count > 5 && pack["bundles"]!.AsArray().All(b => !b!["complete"]!.GetValue<bool>()));
    }
}

public class AlertTests
{
    private static string[] Kinds(JsonNode list) => [.. list["open"]!.AsArray().Select(a => a!["kind"]! + "/" + a["name"]!["en"])];

    [Fact]
    public async Task A_stopped_line_raises_one_alert_that_goes_up_if_ignored_and_ends_by_itself()
    {
        await using var f = await Factory.Open();
        var alerts = f.Get<AlertService>();
        Assert.True(alerts.Check());
        Assert.Equal(false, alerts.Check());
        var supervisor = await f.As("supervisor");
        bool Has(string[] kinds) => kinds.Contains("lineStopped/Line 3");
        Assert.True(Has(Kinds(await supervisor.Get("/api/alerts"))));
        Assert.Equal(false, Has(Kinds(await (await f.As("quality")).Get("/api/alerts"))));

        f.Clock.Now = f.Clock.Now.AddMinutes(11);
        alerts.Check();
        var alert = (await supervisor.Get("/api/alerts"))["open"]!.AsArray().First(a => a!["kind"]!.ToString() == "lineStopped")!;
        Assert.True(alert["escalatedAt"] is not null);

        await supervisor.Post("/api/lines/3/resume");
        alerts.Check();
        var after = await supervisor.Get("/api/alerts");
        Assert.Equal(false, Has(Kinds(after)));
        Assert.True(after["ended"]!.AsArray().Any(a => a!["kind"]!.ToString() == "lineStopped"));
    }

    [Fact]
    public async Task An_alert_somebody_took_on_does_not_go_up()
    {
        await using var f = await Factory.Open();
        var alerts = f.Get<AlertService>();
        alerts.Check();
        var client = await f.As("supervisor");
        var id = (await client.Get("/api/alerts"))["open"]!.AsArray().First(a => a!["kind"]!.ToString() == "lineStopped")!.Int("id");
        Assert.Equal(200, (await client.Post($"/api/alerts/{id}/seen")).Status);
        Assert.Equal("alert.seen", (await client.Post($"/api/alerts/{id}/seen")).Body.Code());
        Assert.Equal(404, (await (await f.As("quality")).Post($"/api/alerts/{id}/seen")).Status);
        f.Clock.Now = f.Clock.Now.AddMinutes(30);
        alerts.Check();
        Assert.True(f.Data.Alerts.First(a => a.Id == id).EscalatedAt is null);
    }

    [Fact]
    public async Task Every_kind_of_trouble_can_be_found_and_switched_off()
    {
        await using var f = await Factory.Open();
        var manager = await f.As("manager");
        async Task Rule(string kind, int limit, bool enabled = true) => Assert.Equal(200, (await manager.Put("/api/alert-rules", new { kind, limit, escalateAfter = 10, enabled })).Status);
        await Rule("lineBehind", 1);
        await Rule("pileUp", 1);
        await Rule("faultRate", 1);
        var bundle = f.Data.Bundles.Values.First(b => b.OrderId == 1 && b.Route.IsComplete);
        await manager.Post("/api/defects", new { bundleCode = bundle.Code, sequence = 10, type = "stain", pieces = 5 });
        await manager.Put("/api/orders/1/ship-date", new { shipOn = f.Clock.Now.Day().AddDays(1) });
        f.Get<AlertService>().Check();
        var open = f.Data.Alerts.Where(a => a.EndedAt is null).Select(a => a.Kind).Distinct().Order().ToArray();
        Assert.Equal(["faultRate", "lineBehind", "lineStopped", "pileUp", "serviceDue", "shipmentLate"], open);
        foreach (var kind in open) await Rule(kind, 1, false);
        f.Get<AlertService>().Check();
        Assert.Equal(0, f.Data.Alerts.Count(a => a.EndedAt is null));
    }
}

public class PlanningTests
{
    private static object Queue(int lineId, params (int Order, int Pieces)[] jobs) => new { lineId, jobs = jobs.Select(j => new { orderId = j.Order, pieces = j.Pieces }) };

    [Fact]
    public async Task Moving_an_order_to_a_free_line_brings_its_date_forward()
    {
        await using var f = await Factory.Open();
        var client = await f.As("manager");
        string? Ready(JsonNode board, int id) => board["orders"]!.AsArray().First(o => o!.Int("id") == id)!["readyOn"]?.ToString();
        var before = await client.Get("/api/planning");
        Assert.True(Ready(before, 4) is null);
        // The whole hoodie order behind the polo shirts on line 1.
        var plan = new[] { Queue(1, (1, 6000), (4, 3400)) };
        var preview = await client.Post("/api/planning/preview", plan);
        var date = Ready(preview.Body!, 4);
        Assert.True(date is not null);
        Assert.True(Ready(await client.Get("/api/planning"), 4) is null);
        Assert.Equal(200, (await client.Put("/api/planning", plan)).Status);
        Assert.Equal(date, Ready(await client.Get("/api/planning"), 4));
        // The orders page tells the same story.
        Assert.Equal(date, (await client.Get("/api/orders/4"))["order"]!["readyOn"]!.ToString());
        var shared = await client.Post("/api/planning/preview", new[] { Queue(1, (1, 6000), (4, 1700)), Queue(2, (2, 9200), (5, 5800)), Queue(3, (3, 4240), (4, 1700), (6, 2000)) });
        Assert.True(Ready(shared.Body!, 4) is not null);
    }

    [Fact]
    public async Task Impossible_plans_are_refused_with_the_reason()
    {
        await using var f = await Factory.Open();
        var client = await f.As("manager");
        async Task<string> Try(object queue) => (await client.Put("/api/planning", new[] { queue })).Body.Code();
        Assert.Equal("plan.tooMany", await Try(Queue(1, (1, 6000), (4, 3401))));
        Assert.Equal("plan.runningFirst", await Try(Queue(1, (4, 2000), (1, 6000))));
        Assert.Equal("plan.belowSewn", await Try(Queue(1, (1, 10))));
        Assert.Equal("plan.orderTwice", await Try(Queue(1, (1, 5000), (1, 1000))));
        Assert.Equal(403, (await (await f.As("supervisor")).Put("/api/planning", new[] { Queue(1, (1, 6000)) })).Status);
    }

    [Fact]
    public async Task A_line_moves_on_to_its_next_order_and_may_still_finish_old_bundles()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var open = f.Data.Bundles.Values.First(b => b.LineId == 1 && !b.Route.IsComplete);
        var step = f.Data.Styles[0].Operations.First(o => open.Route.WaitingAt(o.Sequence) > 0).Sequence;
        var reply = await client.Post("/api/lines/1/next");
        Assert.Equal("NV-4502", reply.Body!["line"]!["orderNumber"]!.ToString());
        Assert.Equal(200, (await client.Post($"/api/bundles/{open.Code}/scans", new { operatorCode = "E101", sequence = step, good = 1, rejected = 0 })).Status);
        Assert.Equal("line.noNext", (await client.Post("/api/lines/1/next")).Body.Code());
    }

    [Fact]
    public async Task Suggested_moves_speed_the_line_up_and_can_be_taken_over()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var plan = await client.Get("/api/lines/1/rebalance");
        var moves = plan["moves"]!.AsArray();
        Assert.True(plan["after"]!.GetValue<double>() >= plan["before"]!.GetValue<double>());
        Assert.True(moves.Count is > 0 and <= 4);
        var seats = moves.Select(m => new { operatorId = m!.Int("operatorId"), sequence = m!.Int("toSequence") }).ToArray();
        var line = await client.Post("/api/lines/1/seats", seats);
        Assert.Equal(200, line.Status);
        Assert.Equal(seats[0].sequence, line.Body!["people"]!.AsArray().First(p => p!.Int("id") == seats[0].operatorId)!.Int("seat"));
        Assert.True(Math.Abs((await client.Get("/api/lines/1/rebalance"))["before"]!.GetValue<double>() - plan["after"]!.GetValue<double>()) < 0.001);
    }

    [Fact]
    public async Task The_learning_curve_follows_what_the_line_did()
    {
        await using var f = await Factory.Open();
        var learning = (await (await f.As("supervisor")).Get("/api/lines/1"))["learning"]!;
        var done = learning["done"]!.AsArray().Select(x => x!.GetValue<double>()).ToList();
        Assert.Equal(8, done.Count);
        Assert.True(done[^1] > done[0]);
        Assert.True(learning["level"]!.GetValue<double>() is > 0.4 and < 0.9);
    }
}

public class PortalTests
{
    [Fact]
    public async Task A_buyer_sees_only_their_own_orders_and_nothing_of_the_factory()
    {
        await using var f = await Factory.Open();
        var buyer = await f.As("buyer");
        var orders = (await buyer.Get("/api/portal/orders")).AsArray();
        Assert.Equal(["NV-4471", "NV-4502"], orders.Select(o => o!["number"]!.ToString()).ToArray());
        Assert.Equal(200, await buyer.Status("/api/portal/orders/1"));
        // Another buyer's order and one that never existed look the same.
        Assert.Equal(404, await buyer.Status("/api/portal/orders/2"));
        Assert.Equal(404, await buyer.Status("/api/portal/orders/999"));
        foreach (var url in new[] { "/api/orders", "/api/floor", "/api/overview", "/api/search?q=lumo", "/api/quality", "/api/lines/1", "/api/planning", "/api/alerts", "/api/machines", "/api/styles", "/api/admin/users", "/api/admin/audit" })
            Assert.Equal(403, await buyer.Status(url));
        Assert.Equal(403, (await buyer.Post("/hub/negotiate")).Status);
        Assert.Equal(403, await (await f.As("manager")).Status("/api/portal/orders"));
        var text = (await buyer.Get("/api/portal/orders/1")).ToJsonString();
        foreach (var word in new[] { "rejected", "inRework", "operator", "Lumo", "wage" }) Assert.True(!text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}

public class MachineApiTests
{
    [Fact]
    public async Task A_machine_that_keeps_failing_is_first_on_the_list_until_it_is_serviced()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var first = (await client.Get("/api/machines"))["machines"]![0]!;
        Assert.Equal("failing", first["state"]!.ToString());
        Assert.Equal("machine.note", (await client.Post($"/api/machines/{first.Int("id")}/service", new { note = " " })).Body.Code());
        var after = await client.Post($"/api/machines/{first.Int("id")}/service", new { note = "New hook" });
        Assert.Equal("good", after.Body!["state"]!.ToString());
        Assert.Equal("New hook", after.Body!["history"]![0]!["note"]!.ToString());
    }

    [Fact]
    public async Task A_breakdown_can_only_be_put_on_a_machine_of_that_line()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var other = f.Data.Machines.First(m => m.LineId == 2).Id;
        var own = f.Data.Machines.First(m => m.LineId == 1);
        Assert.Equal("stop.otherMachine", (await client.Post("/api/lines/1/stop", new { reason = "machine", machineId = other })).Body.Code());
        var line = await client.Post("/api/lines/1/stop", new { reason = "machine", machineId = own.Id });
        Assert.Equal(own.Code, line.Body!["line"]!["stopped"]!["machine"]!.ToString());
    }
}

public class AdminTests
{
    [Fact]
    public async Task An_empty_factory_is_set_up_once_and_then_runs_an_order_to_the_end()
    {
        await using var f = await Factory.Open(demo: false);
        var boss = f.Visitor();
        Assert.True((await boss.Get("/api/status"))["needsSetup"]!.GetValue<bool>());
        var setup = new { factoryName = "Test factory", email = "Boss@Example.com", name = "Boss", password = "long enough" };
        Assert.Equal("user.password", (await boss.Post("/api/setup", new { factoryName = "T", email = "a@b.co", name = "B", password = "short" })).Body.Code());
        Assert.Equal(200, (await boss.Post("/api/setup", setup)).Status);
        Assert.Equal("setup.done", (await f.Visitor().Post("/api/setup", setup)).Body.Code());

        var line = (await boss.Post("/api/admin/lines", new { name = new { en = "Line A", bn = "" }, targetEfficiency = 0.6 })).Body!.Int("id");
        var step = new { sequence = 1, name = new { en = "Sew", bn = "" }, machine = "overlock", smv = 2.0, paisaPerDozen = 1200 };
        var style = (await boss.Post("/api/styles", new { code = "x-1", name = new { en = "Shirt", bn = "" }, operations = new[] { step } })).Body!.Int("id");
        await boss.Post("/api/admin/operators", new { code = "a1", name = new { en = "Ann", bn = "" }, lineId = line, monthlyWage = 1_500_000, machines = Array.Empty<string>() });
        var order = (await boss.Post("/api/orders", new { number = "O-1", buyer = "Buyer", styleId = style, shipOn = f.Clock.Now.Day().AddDays(30), colours = new[] { new { colour = new { en = "Red", bn = "" }, swatch = "#f00", sizes = new[] { new { size = "M", pieces = 30 } } } } })).Body!["order"]!.Int("id");
        Assert.Equal(200, (await boss.Put("/api/planning", new[] { new { lineId = line, jobs = new[] { new { orderId = order, pieces = 30 } } } })).Status);
        var lay = (await boss.Post($"/api/orders/{order}/plan", new { colour = "Red", maxPlies = 30, maxGarments = 4 })).Body!["lays"]![0]!.Int("id");
        await boss.Post($"/api/orders/{order}/lays/{lay}/cut", new { rolls = new[] { new { rollNumber = "R1", shade = "A", plies = 30 } }, maxPieces = 30 });
        Assert.Equal(200, (await boss.Post("/api/bundles/B000001/scans", new { operatorCode = "A1", sequence = 10, good = 30, rejected = 0 })).Status);
        await boss.Post($"/api/orders/{order}/stages", new { stage = "finished", pieces = 30 });
        var packed = await boss.Post($"/api/orders/{order}/stages", new { stage = "packed", pieces = 30 });
        Assert.Equal(30, packed.Body!["order"]!.Int("packed"));
        Assert.Equal("onTime", packed.Body!["order"]!["risk"]!.ToString());
        Assert.Equal("style.inUse", (await boss.Put($"/api/styles/{style}", new { code = "x-1", name = new { en = "Shirt", bn = "" }, operations = new[] { step, step } })).Body.Code());
    }

    [Fact]
    public async Task Blocking_someone_ends_their_open_session_and_the_last_manager_stays()
    {
        await using var f = await Factory.Open(demo: false);
        var boss = f.Visitor();
        await boss.Post("/api/setup", new { factoryName = "T", email = "boss@example.com", name = "Boss", password = "long enough" });
        object User(bool active, string role = "quality", string? password = null) => new { email = "q@example.com", name = new { en = "Q", bn = "" }, role, active, password };
        var id = (await boss.Post("/api/admin/users", User(true, password: "also long enough"))).Body!.Int("id");
        var staff = f.Visitor();
        await staff.Post("/api/auth/login", new { email = "q@example.com", password = "also long enough" });
        Assert.Equal(200, await staff.Status("/api/floor"));
        await boss.Put($"/api/admin/users/{id}", User(false));
        Assert.Equal(401, await staff.Status("/api/floor"));
        Assert.Equal("login.wrong", (await staff.Post("/api/auth/login", new { email = "q@example.com", password = "also long enough" })).Body.Code());
        Assert.Equal("user.lastManager", (await boss.Put("/api/admin/users/1", new { email = "boss@example.com", name = new { en = "Boss", bn = "" }, role = "quality", active = true })).Body.Code());
        Assert.Equal("user.currentPassword", (await boss.Post("/api/auth/password", new { current = "wrong", next = "another long one" })).Body.Code());
        Assert.Equal(204, (await boss.Post("/api/auth/password", new { current = "long enough", next = "another long one" })).Status);
        Assert.Equal(200, await boss.Status("/api/floor"));
    }

    [Fact]
    public async Task Demo_accounts_cannot_be_locked_by_a_visitor()
    {
        await using var f = await Factory.Open();
        var boss = await f.As("manager");
        Assert.Equal("user.demo", (await boss.Put("/api/admin/users/2", new { email = "x@x.co", name = new { en = "X", bn = "" }, role = "quality", active = false })).Body.Code());
        Assert.Equal("user.demo", (await boss.Post("/api/auth/password", new { current = DemoData.Password, next = "something else" })).Body.Code());
    }
}

public class StorageTests
{
    /// <summary>Writes 0.5500 as 0.55. A database column has a fixed number of decimals, the value is the same.</summary>
    private sealed class PlainDecimal : System.Text.Json.Serialization.JsonConverter<decimal>
    {
        public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDecimal();
        public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) => writer.WriteNumberValue(value / 1.0000000000000000000000000000m);
    }
    private static readonly JsonSerializerOptions Plain = new() { Converters = { new PlainDecimal() } };

    /// <summary>Does something of everything, then loads the factory afresh from what was saved and compares.</summary>
    [Fact]
    public async Task Everything_that_changed_was_really_saved()
    {
        await using var f = await Factory.Open();
        var boss = await f.As("manager");
        async Task Ok(Task<(int Status, JsonNode? Body)> call) { var (status, body) = await call; if (status is not (200 or 204)) throw new InvalidOperationException($"{status} {body}"); }
        static object Name(string en) => new { en, bn = "" };

        var bundle = f.Data.Bundles.Values.First(b => b.OrderId == 1 && b.LineId is null);
        await Ok(boss.Post($"/api/bundles/{bundle.Code}/scans", new { operatorCode = "E101", sequence = 10, good = 3, rejected = 1 }));
        await Ok(boss.Post("/api/lines/3/resume"));
        await Ok(boss.Post("/api/lines/2/stop", new { reason = "power" }));
        await Ok(boss.Put($"/api/operators/{f.Data.Operators.First(o => !f.Data.Attendance.Contains((o.Id, f.Clock.Now.Day()))).Id}/present", new { present = true }));
        await Ok(boss.Post("/api/lines/1/seats", new[] { new { operatorId = 1, sequence = 10 } }));
        await Ok(boss.Post("/api/orders/4/plan", new { colour = "Rust", maxPlies = 80, maxGarments = 8 }));
        await Ok(boss.Post("/api/orders/4/plan", new { colour = "Rust", maxPlies = 60, maxGarments = 6 }));
        var lay = f.Data.Order(4).Lays[0];
        await Ok(boss.Post($"/api/orders/4/lays/{lay.Id}/cut", new { rolls = new[] { new { rollNumber = "R1", shade = "A", plies = lay.Plies } }, maxPieces = 25 }));
        await Ok(boss.Post("/api/orders/1/stages", new { stage = "finished", pieces = 7 }));
        await Ok(boss.Put("/api/orders/1/ship-date", new { shipOn = f.Clock.Now.Day().AddDays(20) }));
        await Ok(boss.Post("/api/defects", new { bundleCode = "B000001", sequence = 10, type = "stain", pieces = 1 }));
        await Ok(boss.Post($"/api/defects/{f.Data.Defects[^1].Id}/rework"));
        await Ok(boss.Post("/api/inspections", new { orderId = 2, lot = 200, critical = 0, major = 0, minor = 0 }));
        await Ok(boss.Put("/api/planning", new[] { new { lineId = 1, jobs = new[] { new { orderId = 1, pieces = 6000 }, new { orderId = 4, pieces = 3000 } } } }));
        await Ok(boss.Post("/api/lines/1/next"));
        await Ok(boss.Post("/api/machines/1/service", new { note = "Oiled" }));
        await Ok(boss.Post("/api/machines", new { code = "m900", kind = "overlock", lineId = 1, serviceEveryDays = 30 }));
        await Ok(boss.Put("/api/machines/2", new { code = "", kind = "flatlock", lineId = 2, serviceEveryDays = 10, active = false }));
        await Ok(boss.Post("/api/admin/users", new { email = "new@example.com", name = Name("New"), role = "buyer", buyer = "Nordvik", active = true, password = "long enough" }));
        await Ok(boss.Post("/api/admin/operators", new { code = "e900", name = Name("Zed"), lineId = 1, monthlyWage = 100, machines = new[] { "bartack" } }));
        await Ok(boss.Put("/api/admin/operators/5", new { code = "", name = Name("Moved"), lineId = 2, monthlyWage = 200, machines = Array.Empty<string>(), active = false }));
        await Ok(boss.Post("/api/admin/lines", new { name = Name("Line 4"), targetEfficiency = 0.5 }));
        await Ok(boss.Put("/api/admin/lines/2", new { name = Name("Second"), targetEfficiency = 0.55 }));
        await Ok(boss.Post("/api/styles", new { code = "n-1", name = Name("New"), operations = new[] { new { sequence = 1, name = Name("Sew"), machine = "overlock", smv = 1.25, paisaPerDozen = 900 } } }));
        await Ok(boss.Put("/api/admin/settings", new { name = "Renamed", start = "07:30:00", breakFrom = "12:30:00", breakTo = "13:15:00", end = "16:45:00", weeklyHoliday = "sunday", holidays = new[] { "2027-02-21" } }));
        await Ok(boss.Put("/api/alert-rules", new { kind = "pileUp", limit = 77, escalateAfter = 12, enabled = false }));
        f.Get<AlertService>().Check();
        await Ok(boss.Post($"/api/alerts/{f.Data.Alerts.First(a => a.EndedAt is null).Id}/seen"));

        var again = new FloorData();
        foreach (var row in f.Get<IFloorDatabase>().Load()) again.Add(row);
        foreach (var type in FloorData.LoadOrder)
        {
            string[] Rows(FloorData d) => [.. All(d).Where(r => r.GetType() == type).OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => JsonSerializer.Serialize(r, type, Plain))];
            string[] memory = Rows(f.Data), saved = Rows(again);
            Assert.Equal(memory.Length, saved.Length);
            foreach (var (a, b) in memory.Zip(saved)) Assert.Equal(a, b);
        }
        Assert.Equal(f.Data.Bundles.Values.Sum(b => b.Route.Finished), again.Bundles.Values.Sum(b => b.Route.Finished));
        Assert.True(again.Attendance.SetEquals(f.Data.Attendance));
    }

    private static IEnumerable<IRow> All(FloorData d) =>
    [
        d.Settings, .. d.Users, .. d.Styles, .. d.Orders, .. d.Orders.SelectMany(o => o.Lays), .. d.Orders.SelectMany(o => o.Stages), .. d.Lines, .. d.Operators, .. d.Bundles.Values, .. d.Scans,
        .. d.Machines, .. d.Stoppages, .. d.Defects, .. d.Inspections, .. d.Jobs, .. d.Services, .. d.Rules, .. d.Alerts, .. d.Audit,
    ];

    [Fact]
    public async Task Every_change_names_its_maker_in_the_activity_list()
    {
        await using var f = await Factory.Open();
        await (await f.As("supervisor")).Post("/api/lines/1/stop", new { reason = "power" });
        var boss = await f.As("manager");
        var row = (await boss.Get("/api/admin/audit?area=line"))["rows"]![0]!;
        Assert.Equal("Shirin Sultana line.stop Line 1", $"{row["by"]} {row["action"]} {row["subject"]}");
        Assert.Equal(403, await (await f.As("supervisor")).Status("/api/admin/audit"));
    }

    [Fact]
    public void A_change_the_database_refuses_does_not_stay_in_memory()
    {
        var database = new Failing(new MemoryDatabase([new FactorySettings { Name = "Before" }]));
        var store = new FloorStore(database, new Nobody(), new TestClock());
        database.Broken = true;
        Assert.Throws<IOException>(() => store.Change(c => { c.Data.Settings.Name = "After"; c.Update(c.Data.Settings); return 0; }));
        Assert.Equal("Before", store.Use(d => d.Settings.Name));
        Assert.Throws<RuleException>(() => store.Change<int>(c => { c.Data.Settings.Name = "Half done"; c.Update(c.Data.Settings); throw new RuleException("x"); }));
        Assert.Equal("Before", store.Use(d => d.Settings.Name));
    }

    private sealed class Nobody : IActor { public string Name => "test"; }
    private sealed class Failing(MemoryDatabase inner) : IFloorDatabase
    {
        public bool Broken { get; set; }
        public IEnumerable<IRow> Load() => inner.Load();
        public void Commit(IReadOnlyList<RowChange> changes) { if (Broken) throw new IOException("disk full"); inner.Commit(changes); }
    }
}
