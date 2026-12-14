using Franchise.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Franchise.Api.Modules.Selling;

/// <summary>Kitchen screens join their outlet's group and receive order changes live.</summary>
[Authorize]
public class KitchenHub : Hub
{
    public static string Group(int outletId) => $"outlet-{outletId}";

    public Task JoinOutlet(int outletId)
    {
        if (Context.User is null || !Context.User.CanUseOutlet(outletId, Roles.OutletRoles))
            throw new HubException("You can't follow this outlet's orders.");
        return Groups.AddToGroupAsync(Context.ConnectionId, Group(outletId));
    }

    public Task LeaveOutlet(int outletId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(outletId));
}
