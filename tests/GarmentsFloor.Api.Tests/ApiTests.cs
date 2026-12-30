using System.Net.Http.Json;
using GarmentsFloor.Api.Data;
using Xunit;

namespace GarmentsFloor.Api.Tests;

public class ApiTests
{
    private static BundleTicket Uncut(Factory f, int line) => f.Data.Bundles.Values.First(b => b.OrderId == line && b.LineId is null);

    [Fact]
    public async Task Nothing_is_readable_without_signing_in()
    {
        await using var f = await Factory.Open();
        foreach (var url in new[] { "/api/floor", "/api/overview", "/api/search?q=nv", "/api/orders", "/api/pay/2026/12", "/api/bundles/B000001", "/hub/negotiate" })
            Assert.Equal(401, (int)(await f.Visitor().GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_address_get_the_same_answer()
    {
        await using var f = await Factory.Open();
        var wrong = await f.Visitor().Post("/api/auth/login", new { email = "manager@garments.demo", password = "nope" });
        var unknown = await f.Visitor().Post("/api/auth/login", new { email = "nobody@garments.demo", password = "nope" });
        Assert.Equal(422, wrong.Status);
        Assert.Equal(wrong.Body!.ToJsonString(), unknown.Body!.ToJsonString());
    }

    [Theory]
    [InlineData("quality", "/api/lines/1/stop")]
    [InlineData("accounts", "/api/bundles/B000001/scans")]
    [InlineData("supervisor", "/api/orders/1/plan")]
    [InlineData("cutting", "/api/orders")]
    [InlineData("supervisor", "/api/defects")]
    [InlineData("quality", "/api/orders/1/stages")]
    [InlineData("supervisor", "/api/machines")]
    [InlineData("accounts", "/api/machines/1/service")]
    [InlineData("accounts", "/api/scans/sync")]
    [InlineData("supervisor", "/api/admin/users")]
    public async Task Each_role_changes_only_its_own_work(string who, string url)
    {
        await using var f = await Factory.Open();
        Assert.Equal(403, (await (await f.As(who)).Post(url)).Status);
    }

    [Fact]
    public async Task Only_accounts_and_the_manager_see_pay()
    {
        await using var f = await Factory.Open();
        Assert.Equal(403, (int)(await (await f.As("supervisor")).GetAsync("/api/pay/2026/12")).StatusCode);
        Assert.Equal(200, (int)(await (await f.As("accounts")).GetAsync("/api/pay/2026/12")).StatusCode);
    }

    [Fact]
    public async Task A_scan_moves_the_bundle_and_the_same_scan_twice_is_refused()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var bundle = Uncut(f, 1);
        var scan = new { operatorCode = "E101", sequence = 10, good = bundle.Bundle.Pieces, rejected = 0 };
        var first = await client.Post($"/api/bundles/{bundle.Code}/scans", scan);
        Assert.Equal(200, first.Status);
        Assert.Equal(20, first.Body!.Int("next"));
        var second = await client.Post($"/api/bundles/{bundle.Code}/scans", scan);
        Assert.Equal(422, second.Status);
        Assert.Equal("scan.tooMany", second.Body.Code());
    }

    [Fact]
    public async Task Ten_scanners_at_once_cannot_take_the_same_pieces()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var bundle = Uncut(f, 1);
        var replies = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.Post($"/api/bundles/{bundle.Code}/scans", new { operatorCode = "E101", sequence = 10, good = bundle.Bundle.Pieces, rejected = 0 })));
        Assert.Equal(1, replies.Count(r => r.Status == 200));
    }

    [Fact]
    public async Task A_stopped_line_takes_no_scans_until_it_runs_again()
    {
        await using var f = await Factory.Open();
        var client = await f.As("supervisor");
        var bundle = Uncut(f, 3);
        var scan = new { operatorCode = f.Data.Operators.First(o => o.LineId == 3).Code, sequence = 10, good = 1, rejected = 0 };
        Assert.Equal("scan.lineStopped", (await client.Post($"/api/bundles/{bundle.Code}/scans", scan)).Body.Code());
        Assert.Equal(200, (await client.Post("/api/lines/3/resume")).Status);
        Assert.Equal(200, (await client.Post($"/api/bundles/{bundle.Code}/scans", scan)).Status);
    }

    [Fact]
    public async Task An_operator_cannot_scan_a_bundle_of_another_order()
    {
        await using var f = await Factory.Open();
        var reply = await (await f.As("supervisor")).Post($"/api/bundles/{Uncut(f, 2).Code}/scans", new { operatorCode = "E101", sequence = 10, good = 1, rejected = 0 });
        Assert.Equal("scan.otherOrder", reply.Body.Code());
    }

    [Fact]
    public async Task An_order_is_planned_cut_and_ticketed_to_the_exact_quantity()
    {
        await using var f = await Factory.Open();
        var client = await f.As("cutting");
        var planned = await client.Post("/api/orders/4/plan", new { colour = "Rust", maxPlies = 80, maxGarments = 8 });
        var lays = planned.Body!["lays"]!.AsArray();
        Assert.Equal(1200, lays.Sum(l => l!.Int("pieces")));

        var lay = lays[0]!;
        var short1 = await client.Post($"/api/orders/4/lays/{lay.Int("id")}/cut", new { rolls = new[] { new { rollNumber = "R1", shade = "A", plies = lay.Int("plies") - 1 } }, maxPieces = 20 });
        Assert.Equal("bundle.plies", short1.Body.Code());
        var cut = await client.Post($"/api/orders/4/lays/{lay.Int("id")}/cut", new { rolls = new[] { new { rollNumber = "R1", shade = "A", plies = lay.Int("plies") } }, maxPieces = 20 });
        Assert.Equal(200, cut.Status);
        var tickets = (await client.Get($"/api/orders/4/lays/{lay.Int("id")}/tickets")).AsArray();
        Assert.Equal(lay.Int("pieces"), tickets.Sum(t => t!.Int("pieces")));
        Assert.Equal(tickets.Count, tickets.Select(t => t!["code"]!.ToString()).Distinct().Count());
        Assert.Equal("cut.started", (await client.Post("/api/orders/4/plan", new { colour = "Rust", maxPlies = 80, maxGarments = 8 })).Body.Code());
    }

    [Fact]
    public async Task No_more_can_be_packed_than_was_finished_nor_finished_than_was_sewn()
    {
        await using var f = await Factory.Open();
        var client = await f.As("manager");
        var order = await client.Get("/api/orders/1");
        var free = order.Int("canFinish");
        Assert.Equal("stage.tooManyFinished", (await client.Post("/api/orders/1/stages", new { stage = "finished", pieces = free + 1 })).Body.Code());
        var after = await client.Post("/api/orders/1/stages", new { stage = "finished", pieces = free });
        Assert.Equal(0, after.Body!.Int("canFinish"));
        Assert.Equal(order.Int("canPack") + free, after.Body!.Int("canPack"));
        Assert.Equal("stage.tooManyPacked", (await client.Post("/api/orders/1/stages", new { stage = "packed", pieces = 1_000_000 })).Body.Code());
    }

    [Fact]
    public async Task A_defect_names_whoever_sewed_it_and_holds_its_pieces_back_until_repaired()
    {
        await using var f = await Factory.Open();
        var client = await f.As("manager");
        var bundle = f.Data.Bundles.Values.First(b => b.OrderId == 1 && b.Route.IsComplete && b.Bundle.Pieces >= 5);
        var sewer = f.Data.Operators.First(o => o.Id == bundle.Route.Scans.First(s => s.Sequence == 30).OperatorId);
        var before = (await client.Get("/api/orders/1")).Int("canFinish");
        var defect = await client.Post("/api/defects", new { bundleCode = bundle.Code, sequence = 30, type = "openSeam", pieces = 3 });
        Assert.Equal(sewer.Name.En, defect.Body!["operator"]!["en"]!.ToString());
        Assert.Equal(before - 3, (await client.Get("/api/orders/1")).Int("canFinish"));
        await client.Post($"/api/defects/{defect.Body!.Int("id")}/rework");
        Assert.Equal(before, (await client.Get("/api/orders/1")).Int("canFinish"));
    }

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(1, 0, 0, false)]
    [InlineData(0, 1000, 0, false)]
    public async Task Final_inspection_fails_on_one_critical_defect_or_too_many_others(int critical, int major, int minor, bool passes)
    {
        await using var f = await Factory.Open();
        var reply = await (await f.As("quality")).Post("/api/inspections", new { orderId = 2, lot = 300, critical, major, minor });
        Assert.Equal(passes, reply.Body!["passed"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Pay_adds_up_to_the_scans_and_never_falls_below_the_guarantee()
    {
        await using var f = await Factory.Open();
        var day = f.Clock.Now;
        var pay = await (await f.As("accounts")).Get($"/api/pay/{day.Year}/{day.Month}");
        var rows = pay["rows"]!.AsArray();
        Assert.Equal(f.Data.Operators.Count, rows.Count);
        foreach (var row in rows)
        {
            Assert.True(row!["total"]!.GetValue<long>() >= row["guaranteed"]!.GetValue<long>());
            var twelfths = row["work"]!.AsArray().Sum(w => (long)w!.Int("pieces") * w!.Int("paisaPerDozen"));
            Assert.Equal((twelfths + 11) / 12, row["earned"]!.GetValue<long>());
        }
    }

    [Fact]
    public async Task The_overview_agrees_with_the_floor_and_the_orders()
    {
        await using var f = await Factory.Open();
        var client = await f.As("manager");
        var overview = await client.Get("/api/overview");
        var lines = (await client.Get("/api/floor"))["lines"]!.AsArray();
        var orders = (await client.Get("/api/orders")).AsArray();
        Assert.Equal(lines.Sum(l => l!.Int("made")), overview.Int("made"));
        var today = overview["days"]!.AsArray().Last()!;
        Assert.Equal(overview.Int("made"), today.Int("made"));
        Assert.Equal(orders.Sum(o => o!.Int("finished") - o!.Int("packed")), overview["waiting"]!.Int("piecesToPack"));
        Assert.Equal(1, overview["waiting"]!.Int("stoppedLines"));
    }

    [Theory]
    [InlineData("nv-44", "order", "/orders/1")]
    [InlineData("e101", "operator", "/lines/1")]
    [InlineData("রিনা", "operator", "/lines/1")]
    [InlineData("b000200", "bundle", "/scan/B000200")]
    public async Task Search_finds_orders_people_and_bundles(string text, string kind, string path)
    {
        await using var f = await Factory.Open();
        var hit = (await (await f.As("quality")).Get($"/api/search?q={Uri.EscapeDataString(text)}"))[0]!;
        Assert.Equal(kind, hit["kind"]!.ToString());
        Assert.Equal(path, hit["path"]!.ToString());
    }

    [Fact]
    public async Task Unknown_addresses_under_api_are_not_answered_with_the_web_page()
    {
        await using var f = await Factory.Open();
        Assert.Equal(404, (int)(await f.Visitor().GetAsync("/api/nothing")).StatusCode);
        Assert.Equal("notFound.bundle", (await (await (await f.As("manager")).GetAsync("/api/bundles/B999999")).Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonNode>()).Code());
    }
}

public class DemoTests
{
    [Fact]
    public void Demo_works_on_every_day_of_the_week_and_never_contradicts_itself()
    {
        for (var i = 0; i < 7; i++)
        {
            var d = new FloorData();
            foreach (var row in new MemoryDatabase(new DemoData(new DateOnly(2027, 1, 1).AddDays(i)).Rows).Load()) d.Add(row);
            foreach (var o in d.Orders)
            {
                var sewn = d.Bundles.Values.Where(b => b.OrderId == o.Id).Sum(b => b.Route.Finished);
                Assert.True(o.At(Stage.Packed) <= o.At(Stage.Finished) && o.At(Stage.Finished) <= sewn && sewn <= o.Pieces);
            }
        }
    }
}
