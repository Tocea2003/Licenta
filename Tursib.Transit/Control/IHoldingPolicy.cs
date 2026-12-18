using Tursib.Transit.Network;

namespace Tursib.Transit.Control;

/// <summary>
/// Context a holding policy sees when a vehicle arrives at a stop. Kept tiny on purpose: the
/// real holding policies (and the richer state they need) come in stage 4; the simulation
/// engine only needs to ask "how long should this vehicle be held here?".
/// </summary>
/// <param name="VehicleId">The vehicle that just arrived (pooled id, e.g. route_12_bus_0).</param>
/// <param name="TripId">The trip the vehicle is running.</param>
/// <param name="RouteId">Route of the trip.</param>
/// <param name="DirectionId">Direction of the trip.</param>
/// <param name="StopIndex">Index of the stop along the pattern (0-based).</param>
/// <param name="StopId">GTFS stop id of that stop.</param>
/// <param name="ArrivalSec">Arrival time at the stop, seconds since the start of the service day.</param>
/// <param name="HeadwaySec">
/// Seconds since the previous departure from this stop on the same (route, direction) — the
/// signal a headway-based holding policy acts on.
/// </param>
public readonly record struct HoldingContext(
    string VehicleId,
    string TripId,
    int RouteId,
    int DirectionId,
    int StopIndex,
    int StopId,
    double ArrivalSec,
    double HeadwaySec);

/// <summary>
/// Decides how long a vehicle should be held at a control stop. Stage-4 policies implement
/// this; the engine runs as no-control when none is supplied or <see cref="NoControlPolicy"/>
/// is used.
/// </summary>
public interface IHoldingPolicy
{
    /// <summary>Extra seconds to hold the vehicle beyond its dwell (0 for no hold).</summary>
    double HoldSeconds(HoldingContext ctx);
}

/// <summary>Selects which stops a holding policy may act on; null means "every stop".</summary>
public interface IControlStopSelector
{
    bool IsControlStop(int routeId, int directionId, int stopIndex, int stopId);
}

/// <summary>The default policy: never holds. Used when the engine is run without control.</summary>
public sealed class NoControlPolicy : IHoldingPolicy
{
    public static readonly NoControlPolicy Instance = new();

    public double HoldSeconds(HoldingContext ctx) => 0;
}
