using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Cutting;
using GarmentsFloor.Domain.Orders;

namespace GarmentsFloor.Api.Services;

public sealed record OrderView(int Id, string Number, string Buyer, Text Style, DateOnly ShipOn, int Pieces, int Cut, int Sewn, int Finished, int Packed, int Rejected, int InRework, DateOnly? ReadyOn, ShipmentRisk? Risk);
public sealed record LayView(int Id, Text Colour, string Swatch, int Number, int Plies, int Pieces, IReadOnlyList<SizeQuantity> Marker, DateTimeOffset? CutAt, int Bundles);
public sealed record OrderDetail(OrderView Order, IReadOnlyList<ColourQuantity> Colours, IReadOnlyList<LayView> Lays, int CanFinish, int CanPack);
public sealed record OrderInput(string Number, string Buyer, int StyleId, DateOnly ShipOn, IReadOnlyList<ColourQuantity> Colours);
public sealed record PlanInput(string Colour, int MaxPlies, int MaxGarments);
public sealed record CutInput(IReadOnlyList<RollInLay> Rolls, int MaxPieces);
public sealed record StageInput(Stage Stage, int Pieces);
public sealed record TicketView(string Code, string OrderNumber, Text Style, Text Colour, string Size, string Shade, string Roll, int Pieces, int Lay);

public sealed class OrderService(FloorStore store, IFloorClock clock)
{
    private const int RecentDays = 6;

    public IReadOnlyList<OrderView> List() => store.Use(d =>
    {
        var plan = Planner.Build(d, Planner.Queues(d), clock.Now.Day());
        return d.Orders.Select(o => View(d, o, clock.Now, plan)).OrderBy(o => o.ShipOn).ToList();
    });

    public OrderDetail Get(int id) => store.Use(d => Detail(d, d.Order(id)));

    public OrderDetail Create(OrderInput input) => store.Change(c =>
    {
        var d = c.Data;
        if (string.IsNullOrWhiteSpace(input.Number) || string.IsNullOrWhiteSpace(input.Buyer)) throw new RuleException("order.required");
        if (d.Orders.Exists(o => o.Number.Equals(input.Number.Trim(), StringComparison.OrdinalIgnoreCase))) throw new RuleException("order.numberTaken", input.Number.Trim());
        if (input.ShipOn <= clock.Now.Day()) throw new RuleException("order.shipDate");
        if (input.Colours is not { Count: > 0 } || input.Colours.Any(x => string.IsNullOrWhiteSpace(x.Colour.En) || x.Pieces < 1 || x.Sizes.Any(s => s.Pieces is < 0 or > 100_000))) throw new RuleException("order.quantities");
        if (input.Colours.Select(x => x.Colour.En.ToUpperInvariant()).Distinct().Count() != input.Colours.Count) throw new RuleException("order.colourTwice");
        d.Style(input.StyleId);
        var order = new Order
        {
            Id = SewingService.Next(d.Orders, o => o.Id),
            Number = input.Number.Trim(), Buyer = input.Buyer.Trim(), StyleId = input.StyleId, ShipOn = input.ShipOn, Colours = input.Colours,
        };
        c.Add(order);
        c.Note("order.create", order.Number, order.Buyer, order.Pieces);
        return Detail(d, order);
    });

    public OrderDetail Plan(int id, PlanInput input) => store.Change(c =>
    {
        var d = c.Data;
        var order = d.Order(id);
        var colour = order.Colours.FirstOrDefault(x => x.Colour.En == input.Colour) ?? throw new NotFoundException("colour");
        if (order.Lays.Exists(l => l.Colour == input.Colour && l.CutAt is not null)) throw new RuleException("cut.started");
        if (input.MaxPlies > 300 || input.MaxGarments > 24) throw new RuleException("cut.limits");
        var plan = CutPlanner.Plan(colour.Sizes, input.MaxPlies, input.MaxGarments);
        foreach (var old in order.Lays.Where(l => l.Colour == input.Colour).ToList()) c.Remove(old);
        AddLays(c, order, input.Colour, plan);
        c.Note("order.plan", order.Number, input.Colour, plan.Count);
        return Detail(d, order);
    });

    public OrderDetail Cut(int id, int layId, CutInput input) => store.Change(c =>
    {
        var d = c.Data;
        var order = d.Order(id);
        var lay = order.Lays.Find(l => l.Id == layId) ?? throw new NotFoundException("lay");
        if (lay.CutAt is not null) throw new RuleException("cut.already");
        if (input.Rolls.Any(r => string.IsNullOrWhiteSpace(r.RollNumber) || string.IsNullOrWhiteSpace(r.Shade))) throw new RuleException("cut.rolls");
        var tickets = CutLay(c, order, lay, input.Rolls, input.MaxPieces, clock.Now);
        c.Note("order.cut", order.Number, lay.Colour, lay.Number, tickets.Count);
        return Detail(d, order);
    });

    public IReadOnlyList<TicketView> Tickets(int id, int layId) => store.Use(d =>
    {
        var order = d.Order(id);
        var lay = order.Lays.Find(l => l.Id == layId) ?? throw new NotFoundException("lay");
        var style = d.StyleOf(order);
        return d.Bundles.Values.Where(b => b.LayId == layId).OrderBy(b => b.Bundle.Number).Select(b => new TicketView(b.Code, order.Number, style.Name,
            order.Colours.First(c => c.Colour.En == b.Colour).Colour, b.Bundle.Size, b.Bundle.Shade, b.Bundle.RollNumber, b.Bundle.Pieces, lay.Lay.Number)).ToList();
    });

    public OrderDetail Move(int id, StageInput input) => store.Change(c =>
    {
        var d = c.Data;
        var order = d.Order(id);
        var free = input.Stage == Stage.Finished ? CanFinish(d, order) : CanPack(order);
        if (input.Pieces < 1) throw new RuleException("stage.quantity");
        if (input.Pieces > free) throw new RuleException(input.Stage == Stage.Finished ? "stage.tooManyFinished" : "stage.tooManyPacked", free);
        c.Add(new StageEntry { Id = SewingService.Next(d.Orders.SelectMany(o => o.Stages), s => s.Id), OrderId = order.Id, Stage = input.Stage, Pieces = input.Pieces, At = clock.Now });
        c.Note(input.Stage == Stage.Finished ? "order.finished" : "order.packed", order.Number, input.Pieces);
        return Detail(d, order);
    });

    internal static void AddLays(FloorChange c, Order order, string colour, IEnumerable<Lay> plan)
    {
        var next = SewingService.Next(c.Data.Orders.SelectMany(o => o.Lays), l => l.Id);
        foreach (var lay in plan) c.Add(new PlannedLay { Id = next++, OrderId = order.Id, Colour = colour, Number = lay.Number, Plies = lay.Plies, Marker = lay.Marker });
    }

    internal static IReadOnlyList<BundleTicket> CutLay(FloorChange c, Order order, PlannedLay lay, IReadOnlyList<RollInLay> rolls, int maxPieces, DateTimeOffset at)
    {
        // Bundle numbers run on through the whole factory, so a ticket code is never printed twice.
        var tickets = Bundler.Tie(lay.Lay, rolls, maxPieces, c.Data.Bundles.Count + 1).Select(b => new BundleTicket
        {
            Code = $"B{b.Number:000000}", OrderId = order.Id, LayId = lay.Id, Colour = lay.Colour, Number = b.Number, Size = b.Size, Shade = b.Shade, RollNumber = b.RollNumber, FirstPly = b.FirstPly, LastPly = b.LastPly,
        }).ToList();
        foreach (var ticket in tickets) c.Add(ticket);
        lay.CutAt = at;
        c.Update(lay);
        return tickets;
    }

    private static int Sewn(FloorData d, Order order) => d.Bundles.Values.Where(b => b.OrderId == order.Id).Sum(b => b.Route.Finished);
    private static int InRework(FloorData d, Order order) => d.Defects.Where(x => x.OrderId == order.Id && x.ReworkedAt is null).Sum(x => x.Pieces);
    /// <summary>Pieces waiting for repair are held back, so a faulty garment cannot be ironed and packed.</summary>
    private static int CanFinish(FloorData d, Order order) => Math.Max(0, Sewn(d, order) - InRework(d, order) - order.At(Stage.Finished));
    private static int CanPack(Order order) => order.At(Stage.Finished) - order.At(Stage.Packed);

    internal static OrderView View(FloorData d, Order order, DateTimeOffset now, FloorPlan plan)
    {
        var bundles = d.Bundles.Values.Where(b => b.OrderId == order.Id).ToList();
        var packed = order.At(Stage.Packed);
        var today = now.Day();
        var recent = new List<int>();
        for (var day = today.AddDays(-1); recent.Count < RecentDays; day = day.AddDays(-1))
        {
            if (d.Calendar.IsWorkday(day)) recent.Add(order.Stages.Where(s => s.Stage == Stage.Packed && s.At.Day() == day).Sum(s => s.Pieces));
        }
        // Days before the order started would drag its speed down, so the average begins at its first packed day.
        while (recent.Count > 1 && recent[^1] == 0) recent.RemoveAt(recent.Count - 1);

        // Counted from last night, because today's work is not finished yet and would make the order look slow.
        var packedToday = order.Stages.Where(s => s.Stage == Stage.Packed && s.At.Day() == today).Sum(s => s.Pieces);
        var forecast = packed >= order.Pieces
            ? ShipmentForecast.Project(0, recent, today, order.ShipOn, d.Calendar)
            : ShipmentForecast.Project(order.Pieces - packed + packedToday, recent, today.AddDays(-1), order.ShipOn, d.Calendar);
        // While pieces are still being sewn, the line plan knows best: it counts the learning days and the queue.
        // Afterwards, or without a full plan, the packing speed is all there is to go by.
        var planned = plan.Orders[order.Id];
        var sewing = bundles.Sum(b => b.Route.Finished) < order.Pieces && packed < order.Pieces;
        var judged = !(sewing && planned.ReadyOn is not null) && order.Stages.Exists(s => s.Stage == Stage.Packed);
        var (readyOn, risk) = judged ? (forecast.ReadyOn, (ShipmentRisk?)forecast.Risk) : (planned.ReadyOn, planned.Risk);
        return new(order.Id, order.Number, order.Buyer, d.StyleOf(order).Name, order.ShipOn, order.Pieces, bundles.Sum(b => b.Bundle.Pieces), bundles.Sum(b => b.Route.Finished),
            order.At(Stage.Finished), packed, bundles.Sum(b => b.Route.Rejected), InRework(d, order), readyOn, risk);
    }

    /// <summary>Moving the date is the buyer's decision. It is written down who agreed to it.</summary>
    public OrderDetail SetShipDate(int id, DateOnly shipOn) => store.Change(c =>
    {
        var order = c.Data.Order(id);
        if (shipOn <= clock.Now.Day()) throw new RuleException("order.shipDate");
        c.Note("order.shipDate", order.Number, order.ShipOn.ToString("O", System.Globalization.CultureInfo.InvariantCulture), shipOn.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        order.ShipOn = shipOn;
        c.Update(order);
        return Detail(c.Data, order);
    });

    private OrderDetail Detail(FloorData d, Order order)
    {
        var bundles = d.Bundles.Values.Where(b => b.OrderId == order.Id).GroupBy(b => b.LayId).ToDictionary(g => g.Key, g => g.Count());
        return new(View(d, order, clock.Now, Planner.Build(d, Planner.Queues(d), clock.Now.Day())), order.Colours, [.. order.Lays.Select(l =>
        {
            var colour = order.Colours.First(c => c.Colour.En == l.Colour);
            return new LayView(l.Id, colour.Colour, colour.Swatch, l.Number, l.Plies, l.Lay.Pieces, l.Marker, l.CutAt, bundles.GetValueOrDefault(l.Id));
        })], CanFinish(d, order), CanPack(order));
    }
}
