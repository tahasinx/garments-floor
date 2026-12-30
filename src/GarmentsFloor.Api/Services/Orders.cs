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

    public IReadOnlyList<OrderView> List() => store.Use(d => d.Orders.Select(o => View(d, o, clock.Now)).OrderBy(o => o.ShipOn).ToList());

    public OrderDetail Get(int id) => store.Use(d => Detail(d, d.Order(id)));

    public OrderDetail Create(OrderInput input) => store.Use(d =>
    {
        if (string.IsNullOrWhiteSpace(input.Number) || string.IsNullOrWhiteSpace(input.Buyer)) throw new RuleException("order.required");
        if (d.Orders.Exists(o => o.Number.Equals(input.Number.Trim(), StringComparison.OrdinalIgnoreCase))) throw new RuleException("order.numberTaken", input.Number.Trim());
        if (input.ShipOn <= clock.Now.Day()) throw new RuleException("order.shipDate");
        if (input.Colours is not { Count: > 0 } || input.Colours.Any(c => string.IsNullOrWhiteSpace(c.Colour.En) || c.Pieces < 1 || c.Sizes.Any(s => s.Pieces is < 0 or > 100_000))) throw new RuleException("order.quantities");
        if (input.Colours.Select(c => c.Colour.En.ToUpperInvariant()).Distinct().Count() != input.Colours.Count) throw new RuleException("order.colourTwice");
        d.Style(input.StyleId);
        var order = new Order
        {
            Id = d.Orders.Count == 0 ? 1 : d.Orders.Max(o => o.Id) + 1,
            Number = input.Number.Trim(), Buyer = input.Buyer.Trim(), StyleId = input.StyleId, ShipOn = input.ShipOn, Colours = input.Colours,
        };
        d.Orders.Add(order);
        return Detail(d, order);
    });

    public OrderDetail Plan(int id, PlanInput input) => store.Use(d =>
    {
        var order = d.Order(id);
        var colour = order.Colours.FirstOrDefault(c => c.Colour.En == input.Colour) ?? throw new NotFoundException("colour");
        if (order.Lays.Exists(l => l.Colour == input.Colour && l.CutAt is not null)) throw new RuleException("cut.started");
        if (input.MaxPlies > 300 || input.MaxGarments > 24) throw new RuleException("cut.limits");
        var plan = CutPlanner.Plan(colour.Sizes, input.MaxPlies, input.MaxGarments);
        order.Lays.RemoveAll(l => l.Colour == input.Colour);
        AddLays(d, order, input.Colour, plan);
        return Detail(d, order);
    });

    public OrderDetail Cut(int id, int layId, CutInput input) => store.Use(d =>
    {
        var order = d.Order(id);
        var lay = order.Lays.Find(l => l.Id == layId) ?? throw new NotFoundException("lay");
        if (lay.CutAt is not null) throw new RuleException("cut.already");
        if (input.Rolls.Any(r => string.IsNullOrWhiteSpace(r.RollNumber) || string.IsNullOrWhiteSpace(r.Shade))) throw new RuleException("cut.rolls");
        CutLay(d, order, lay, input.Rolls, input.MaxPieces, clock.Now);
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

    public OrderDetail Move(int id, StageInput input) => store.Use(d =>
    {
        var order = d.Order(id);
        var free = input.Stage == Stage.Finished ? CanFinish(d, order) : CanPack(order);
        if (input.Pieces < 1) throw new RuleException("stage.quantity");
        if (input.Pieces > free) throw new RuleException(input.Stage == Stage.Finished ? "stage.tooManyFinished" : "stage.tooManyPacked", free);
        order.Stages.Add(new(input.Stage, input.Pieces, clock.Now));
        return Detail(d, order);
    });

    internal static void AddLays(FloorData d, Order order, string colour, IEnumerable<Lay> plan)
    {
        var next = d.Orders.SelectMany(o => o.Lays).Select(l => l.Id).DefaultIfEmpty().Max() + 1;
        foreach (var lay in plan) order.Lays.Add(new PlannedLay { Id = next++, Colour = colour, Lay = lay });
    }

    internal static IReadOnlyList<BundleTicket> CutLay(FloorData d, Order order, PlannedLay lay, IReadOnlyList<RollInLay> rolls, int maxPieces, DateTimeOffset at)
    {
        var route = d.StyleOf(order).Operations.Select(o => o.Sequence).ToArray();
        // Bundle numbers run on through the whole factory, so a ticket code is never printed twice.
        var tickets = Bundler.Tie(lay.Lay, rolls, maxPieces, d.Bundles.Count + 1).Select(b => new BundleTicket
        {
            Code = $"B{b.Number:000000}", OrderId = order.Id, LayId = lay.Id, Colour = lay.Colour, Bundle = b, Route = new(b.Pieces, route),
        }).ToList();
        foreach (var ticket in tickets) d.Bundles.Add(ticket.Code, ticket);
        lay.CutAt = at;
        return tickets;
    }

    private static int Sewn(FloorData d, Order order) => d.Bundles.Values.Where(b => b.OrderId == order.Id).Sum(b => b.Route.Finished);
    private static int InRework(FloorData d, Order order) => d.Defects.Where(x => x.OrderId == order.Id && x.ReworkedAt is null).Sum(x => x.Pieces);
    /// <summary>Pieces waiting for repair are held back, so a faulty garment cannot be ironed and packed.</summary>
    private static int CanFinish(FloorData d, Order order) => Math.Max(0, Sewn(d, order) - InRework(d, order) - order.At(Stage.Finished));
    private static int CanPack(Order order) => order.At(Stage.Finished) - order.At(Stage.Packed);

    private static OrderView View(FloorData d, Order order, DateTimeOffset now)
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
        return new(order.Id, order.Number, order.Buyer, d.StyleOf(order).Name, order.ShipOn, order.Pieces, bundles.Sum(b => b.Bundle.Pieces), bundles.Sum(b => b.Route.Finished),
            order.At(Stage.Finished), packed, bundles.Sum(b => b.Route.Rejected), InRework(d, order), forecast.ReadyOn,
            // Nothing packed on any day means there is no speed to judge by yet, not that work has stopped.
            order.Stages.Exists(s => s.Stage == Stage.Packed) ? forecast.Risk : null);
    }

    private OrderDetail Detail(FloorData d, Order order)
    {
        var bundles = d.Bundles.Values.Where(b => b.OrderId == order.Id).GroupBy(b => b.LayId).ToDictionary(g => g.Key, g => g.Count());
        return new(View(d, order, clock.Now), order.Colours, [.. order.Lays.Select(l =>
        {
            var colour = order.Colours.First(c => c.Colour.En == l.Colour);
            return new LayView(l.Id, colour.Colour, colour.Swatch, l.Lay.Number, l.Lay.Plies, l.Lay.Pieces, l.Lay.Marker, l.CutAt, bundles.GetValueOrDefault(l.Id));
        })], CanFinish(d, order), CanPack(order));
    }
}
