using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Dispatch;
using YMo_BE.Services;

namespace YMo_BE.Hubs;

[Authorize(Policy = DriverAuthentication.DriverPolicy)]
public sealed class DriverSessionHub(IDriverSessionService sessions) : Hub
{
    public static string Group(Guid driverId) => $"driver:{driverId:D}";
    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(Context.User!.DriverId()), Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }
    // Application heartbeat every 20–30s; transport pings do not renew session eligibility.
    public async Task Heartbeat()
    {
        try { await sessions.HeartbeatAsync(Context.User!.DriverId(), Context.ConnectionAborted); }
        catch (BusinessException ex) { throw new HubException(ex.Code); }
    }
}

public sealed class SignalRDriverSessionEvents(IHubContext<DriverSessionHub> hub) : IDriverSessionEvents
{
    public Task ChangedAsync(Guid driverId, DriverSessionResponse session, CancellationToken ct) =>
        hub.Clients.Group(DriverSessionHub.Group(driverId)).SendAsync("SessionChanged", session, ct);
}

public sealed class SignalRDispatchEvents(IHubContext<DriverSessionHub> hub) : IDispatchEvents
{
    public Task ChangedAsync(Guid driverId, CancellationToken ct) =>
        hub.Clients.Group(DriverSessionHub.Group(driverId)).SendAsync("DispatchChanged", ct);
}

public sealed class SignalRDriverNotificationEvents(IHubContext<DriverSessionHub> hub) : IDriverNotificationEvents
{
    public Task ChangedAsync(Guid driverId, CancellationToken ct) =>
        hub.Clients.Group(DriverSessionHub.Group(driverId)).SendAsync("NotificationsChanged", ct);
}
