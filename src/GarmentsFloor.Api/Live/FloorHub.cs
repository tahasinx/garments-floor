using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace GarmentsFloor.Api.Live;

/// <summary>
/// Tells open screens that something changed, never what changed. They ask the API again, so a screen can
/// only ever show what its user is allowed to read, and a missed message does no harm. Buyers are not let in.
/// </summary>
[Authorize(Can.Staff)]
public sealed class FloorHub : Hub;

public sealed class FloorNews(IHubContext<FloorHub> hub)
{
    public Task Line(int id) => hub.Clients.All.SendAsync("line", id);
    public Task Orders() => hub.Clients.All.SendAsync("orders");
    public Task Quality() => hub.Clients.All.SendAsync("quality");
    public Task Alerts() => hub.Clients.All.SendAsync("alerts");
    public Task Machines() => hub.Clients.All.SendAsync("machines");
}
