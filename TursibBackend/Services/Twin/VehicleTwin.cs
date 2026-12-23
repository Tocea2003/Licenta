using Tursib.Contracts;
using Tursib.Transit.Matching;

namespace TursibBackend.Services.Twin;

/// <summary>One sample of a vehicle's time–distance trajectory (for the Marey chart).</summary>
/// <param name="UnixTime">When the sample was taken, unix seconds.</param>
/// <param name="DistanceAlongM">Distance along the matched trip's shape, metres.</param>
public readonly record struct TrajectorySample(long UnixTime, double DistanceAlongM);

/// <summary>
/// The twin's live view of one vehicle: its latest reported position, the trip it was matched
/// to (null until it fits a candidate), and a short trajectory ring sampled every few seconds.
/// Immutable so <see cref="NetworkState"/> can be read by many threads while the single
/// <see cref="TwinService"/> writer replaces whole values.
/// </summary>
public sealed record VehicleTwin(
    VehiclePosition Position,
    TripMatch? Match,
    IReadOnlyList<TrajectorySample> Trajectory,
    DateOnly? ServiceDate = null)
{
    public string VehicleId => Position.VehicleId;

    /// <summary>Matched route when known, else the route the device reported.</summary>
    public int RouteId => Match?.RouteId ?? Position.RouteId;

    public int? DirectionId => Match?.DirectionId ?? Position.DirectionId;

    public long UnixTime => Position.Timestamp;
}
