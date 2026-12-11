using Microsoft.AspNetCore.SignalR;

namespace Franchise.Api.Realtime;

/// <summary>Kitchen screens join their outlet's group and receive order changes live.</summary>
public class KitchenHub : Hub
{
    public static string Group(int outletId) => $"outlet-{outletId}";

    public Task JoinOutlet(int outletId) => Groups.AddToGroupAsync(Context.ConnectionId, Group(outletId));
    public Task LeaveOutlet(int outletId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(outletId));
}
