using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SharePlate.Api.Common;
using SharePlate.Application.Abstractions;
using SharePlate.Application.Contracts;

namespace SharePlate.Api.Realtime;

/// <summary>
/// SignalR hub. Each connection joins two groups: its own user ("user:{id}") and its role ("role:Ngo").
/// The server pushes; clients only listen.
/// </summary>
[Authorize]
public sealed class LiveHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var user = Context.User!;
        await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{user.GetUserId()}");
        var role = user.FindFirst("role")?.Value;
        if (role is not null) await Groups.AddToGroupAsync(Context.ConnectionId, $"role:{role}");
        await base.OnConnectedAsync();
    }
}

/// <summary>Implements the Application's IRealtimeNotifier using SignalR.</summary>
public sealed class SignalRNotifier(IHubContext<LiveHub> hub) : IRealtimeNotifier
{
    public Task DonationCreatedAsync(DonationDto donation) =>
        hub.Clients.Groups($"role:{Roles.Ngo}", $"role:{Roles.Admin}").SendAsync(LiveEvents.DonationCreated, donation);

    public Task DonationStatusChangedAsync(Guid donorUserId, DonationDto donation) =>
        hub.Clients.Groups($"user:{donorUserId}", $"role:{Roles.Admin}", $"role:{Roles.Ngo}")
            .SendAsync(LiveEvents.DonationStatusChanged, donation);

    public Task MatchSuggestedAsync(Guid ngoUserId, MatchDto match) =>
        hub.Clients.Group($"user:{ngoUserId}").SendAsync(LiveEvents.MatchSuggested, match);

    public Task StatsChangedAsync() =>
        hub.Clients.Group($"role:{Roles.Admin}").SendAsync(LiveEvents.StatsChanged);
}
