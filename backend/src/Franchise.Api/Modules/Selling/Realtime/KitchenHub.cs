using Franchise.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Franchise.Api.Modules.Selling;

/// <summary>Kitchen screens join their outlet's group and receive order changes live.</summary>
[Authorize]
public class KitchenHub : Hub
{
    /// <summary>The outlet's group. Every restaurant numbers its outlets from 1, so the restaurant's code is part of the name.</summary>
    public static string Group(int outletId) => Group(Hosting.CurrentRestaurant.Value?.Slug ?? Hosting.Restaurants.MainSlug, outletId);
    static string Group(string restaurant, int outletId) => $"{restaurant}-outlet-{outletId}";

    // From the checked sign-in token: a live connection outlasts the request that opened it.
    string Restaurant => Context.User?.FindFirst(Claims.Restaurant)?.Value ?? Hosting.Restaurants.MainSlug;

    public Task JoinOutlet(int outletId)
    {
        if (Context.User is null || !Context.User.CanUseOutlet(outletId, Roles.OutletRoles))
            throw new HubException("You can't follow this outlet's orders.");
        return Groups.AddToGroupAsync(Context.ConnectionId, Group(Restaurant, outletId));
    }

    public Task LeaveOutlet(int outletId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(Restaurant, outletId));
}
