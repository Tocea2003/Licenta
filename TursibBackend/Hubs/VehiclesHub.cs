using Microsoft.AspNetCore.SignalR;
using TursibBackend.Services.Events;

namespace TursibBackend.Hubs;

/// <summary>
/// Live bus positions for the map. Server → client messages:
/// "snapshot" (all vehicles, on connect), "positions" (changed vehicles, batched),
/// "removed" (ids of vehicles that stopped reporting).
/// <para>
/// The digital twin (stage 3D) adds a "twin" message: a client that calls
/// <see cref="WatchRoute"/> joins the group of a route and receives the matched state of that
/// route's vehicles (trip id, progress, delay, next stop) as it changes. The map messages above
/// are unaffected — the twin uses its own per-route groups.
/// </para>
/// </summary>
public sealed class VehiclesHub : Hub
{
    public const string Path = "/hubs/vehicles";
    public const string SnapshotMessage = "snapshot";
    public const string PositionsMessage = "positions";
    public const string RemovedMessage = "removed";

    /// <summary>Twin state for a watched route (<see cref="Services.Twin.TwinVehicleDto"/> list).</summary>
    public const string TwinMessage = "twin";

    /// <summary>SignalR group name for the twin state of one route.</summary>
    public static string RouteGroup(int routeId) => $"route-{routeId}";

    private readonly LiveVehicleState state;

    public VehiclesHub(LiveVehicleState state) => this.state = state;

    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.SendAsync(SnapshotMessage, state.Snapshot());
        await base.OnConnectedAsync();
    }

    /// <summary>Start receiving the twin state of <paramref name="routeId"/>.</summary>
    public Task WatchRoute(int routeId) => Groups.AddToGroupAsync(Context.ConnectionId, RouteGroup(routeId));

    /// <summary>Stop receiving the twin state of <paramref name="routeId"/>.</summary>
    public Task UnwatchRoute(int routeId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, RouteGroup(routeId));
}
