using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain.Orders;

namespace GarmentsFloor.Api.Services;

public sealed record PortalOrder(int Id, string Number, Text Style, string Swatch, int Pieces, int Cut, int Sewn, int Finished, int Packed, DateOnly ShipOn, DateOnly? ReadyOn, ShipmentRisk? Risk, int Passed);
public sealed record PortalReport(int Id, DateTimeOffset At, int Lot, int Sample, int Critical, int Major, int MajorAccept, int Minor, int MinorAccept, bool Passed, string Inspector);
public sealed record PortalDetail(PortalOrder Order, IReadOnlyList<ColourQuantity> Colours, IReadOnlyList<PortalReport> Reports, string Factory);

/// <summary>
/// What a buyer sees. These are types of their own, so that nothing internal can slip in when a staff page
/// grows a new figure. Another buyer's order answers exactly like one that does not exist.
/// </summary>
public sealed class PortalService(FloorStore store, IFloorClock clock)
{
    public IReadOnlyList<PortalOrder> Orders(string buyer) => store.Use(d =>
    {
        var plan = Planner.Build(d, Planner.Queues(d), clock.Now.Day());
        return d.Orders.Where(o => o.Buyer == buyer).OrderBy(o => o.ShipOn).Select(o => View(d, o, plan)).ToList();
    });

    public PortalDetail Order(string buyer, int id) => store.Use(d =>
    {
        var order = d.Orders.Find(o => o.Id == id && o.Buyer == buyer) ?? throw new NotFoundException("order");
        return new PortalDetail(View(d, order, Planner.Build(d, Planner.Queues(d), clock.Now.Day())), order.Colours,
            [.. d.Inspections.Where(i => i.OrderId == id).OrderByDescending(i => i.At).Select(i => new PortalReport(i.Id, i.At, i.Lot, i.Sample, i.Critical, i.Major, i.MajorAccept, i.Minor, i.MinorAccept, i.Passed, i.Inspector))], d.Settings.Name);
    });

    private PortalOrder View(FloorData d, Order order, FloorPlan plan)
    {
        var o = OrderService.View(d, order, clock.Now, plan);
        return new(o.Id, o.Number, o.Style, order.Colours[0].Swatch, o.Pieces, o.Cut, o.Sewn, o.Finished, o.Packed, o.ShipOn, o.ReadyOn, o.Risk, d.Inspections.Where(i => i.OrderId == o.Id && i.Passed).Sum(i => i.Lot));
    }
}
