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
/// Seconds between the previous departure from this stop on the same (route, direction) and
/// this vehicle's arrival (the stage-3B signal; kept for compatibility).
/// </param>
/// <param name="ForwardHeadwaySec">
/// Exact forward headway if the vehicle left now (end of boarding): seconds since the previous
/// vehicle of the same route/direction left this stop. Null when no vehicle has been through
/// this stop yet (first bus of the run), in which case headway-based policies do not hold.
/// </param>
/// <param name="BackwardHeadwaySec">
/// Gap to the vehicle behind, measured at the previous stop (departure of the follower minus
/// departure of this vehicle there). Null when unknown (first stop, follower not yet past it).
/// </param>
/// <param name="ScheduledHeadwaySec">Timetable headway to the previous trip at this stop (the target H); 0 if unknown.</param>
/// <param name="DelaySec">Arrival delay against the timetable (negative = early).</param>
/// <param name="Progress">How far along its pattern the stop is, 0 (first stop) to 1 (last).</param>
/// <param name="FollowerGapSec">
/// Gap to the next vehicle at the last stop both have left (what an AVL system knows about the bus
/// behind). Null while that vehicle has not left its first stop.
/// </param>
/// <param name="ScheduledFollowerGapSec">Timetable gap to the next departure from this stop; 0 when there is none.</param>
public readonly record struct HoldingContext(
    string VehicleId,
    string TripId,
    int RouteId,
    int DirectionId,
    int StopIndex,
    int StopId,
    double ArrivalSec,
    double HeadwaySec,
    double? ForwardHeadwaySec = null,
    double? BackwardHeadwaySec = null,
    double ScheduledHeadwaySec = 0,
    double DelaySec = 0,
    double Progress = 0,
    double? FollowerGapSec = null,
    double ScheduledFollowerGapSec = 0);

/// <summary>
/// Decides how long a vehicle should be held at a control stop. Stage-4 policies implement
/// this; the engine runs as no-control when none is supplied or <see cref="NoControlPolicy"/>
/// is used.
/// </summary>
public interface IHoldingPolicy
{
    /// <summary>Extra seconds to hold the vehicle beyond its dwell (0 for no hold).</summary>
    double HoldSeconds(HoldingContext ctx);

    /// <summary>Short label for reports (policy and parameters).</summary>
    string Name => GetType().Name;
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

    public string Name => "no-control";
}
