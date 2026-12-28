using System.Collections.Concurrent;
using Fleetly.Api.Platform;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Fleetly.Api.Modules.Tracking;

public sealed record LivePosition(Guid VehicleId, double Longitude, double Latitude, int SpeedKmh, int Heading, DateTimeOffset At);

/// <summary>Live messages of one agency: positions, alerts, and "the calendar changed".</summary>
public interface ILiveClient
{
    Task Positions(IReadOnlyList<LivePosition> positions);
    Task CalendarChanged();
    Task AlertsChanged();
}

[Authorize]
internal sealed class LiveHub(AgencyDirectory directory, IServiceScopeFactory scopes, LiveUpdates live) : Hub<ILiveClient>
{
    /// <summary>The page asks for one agency; the server checks that this person works there.</summary>
    public async Task Watch(string agencySlug)
    {
        var agency = await directory.FindAsync(agencySlug, Context.ConnectionAborted);
        var userId = Context.User!.UserId();
        await using var scope = scopes.CreateAsyncScope();
        if (agency is null || !await scope.ServiceProvider.GetRequiredService<TenantSession>().OpenStaffAsync(agency.Id, userId, Context.ConnectionAborted))
        {
            throw new HubException("NOT_FOUND");
        }

        live.Joined(agency.Id, userId, Context);
        await Groups.AddToGroupAsync(Context.ConnectionId, LiveUpdates.Group(agency.Id), Context.ConnectionAborted);
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        live.Left(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}

internal sealed class LiveUpdates(IHubContext<LiveHub, ILiveClient> hub)
{
    private readonly ConcurrentDictionary<string, (Guid Agency, Guid User, HubCallerContext Connection)> _watchers = new();

    public static string Group(Guid agencyId) => $"agency:{agencyId}";

    public void Joined(Guid agencyId, Guid userId, HubCallerContext connection) =>
        _watchers[connection.ConnectionId] = (agencyId, userId, connection);

    public void Left(string connectionId) => _watchers.TryRemove(connectionId, out _);

    /// <summary>Nobody looks at the map: the simulator can slow down.</summary>
    public bool IsWatched(Guid agencyId) => _watchers.Values.Any(watcher => watcher.Agency == agencyId);

    /// <summary>A person removed from the agency stops receiving positions at once.</summary>
    public void Disconnect(Guid agencyId, Guid userId)
    {
        foreach (var watcher in _watchers.Values.Where(watcher => watcher.Agency == agencyId && watcher.User == userId))
        {
            watcher.Connection.Abort();
        }
    }

    public void CalendarChangedAfterCommit(TenantSession session)
    {
        var agencyId = session.AgencyId;
        session.AfterCommit(_ => hub.Clients.Group(Group(agencyId)).CalendarChanged());
    }

    public void AlertsChangedAfterCommit(TenantSession session)
    {
        var agencyId = session.AgencyId;
        session.AfterCommit(_ => hub.Clients.Group(Group(agencyId)).AlertsChanged());
    }

    public Task SendPositionsAsync(Guid agencyId, IReadOnlyList<LivePosition> positions) =>
        hub.Clients.Group(Group(agencyId)).Positions(positions);
}
