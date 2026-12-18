using Tursib.Transit.Matching;

namespace Tursib.Transit.Headways;

/// <summary>
/// A matched vehicle placed on the canonical pattern of its route/direction (see
/// <see cref="CanonicalMapper"/>): <paramref name="CanonicalDistM"/> is the distance along the
/// canonical pattern's shape, comparable between vehicles whose own trips use different patterns.
/// </summary>
public sealed record VehicleProgress(string VehicleId, TripMatch Match, double CanonicalDistM);

/// <summary>
/// A vehicle's observed time–distance path, expressed in canonical distance. Pure lookup:
/// "when was this vehicle at this distance?".
/// </summary>
public interface ITrajectory
{
    /// <summary>
    /// Unix time (seconds, fractional) at which the vehicle first reached <paramref name="distM"/>,
    /// interpolated between samples; null when the distance lies outside the sampled range
    /// (not reached yet, or older than the kept history).
    /// </summary>
    double? TimeAtDistance(double distM);
}

/// <summary>
/// The gap between two consecutive vehicles of one route/direction.
/// </summary>
/// <param name="DistanceHeadwayM">Leader's distance minus follower's, along the canonical pattern, metres.</param>
/// <param name="TimeHeadwaySec">Observed: now minus the time the leader was at the follower's current distance; null when unknown.</param>
/// <param name="ScheduledHeadwaySec">Planned gap between the two trips at the follower's current position, seconds.</param>
/// <param name="Ratio">TimeHeadwaySec / ScheduledHeadwaySec; null when either is unknown or the scheduled gap is not positive.</param>
public sealed record HeadwaySample(
    int RouteId,
    int DirectionId,
    string LeaderVehicleId,
    string FollowerVehicleId,
    string LeaderTripId,
    string FollowerTripId,
    double DistanceHeadwayM,
    double? TimeHeadwaySec,
    double ScheduledHeadwaySec,
    double? Ratio,
    long UnixTime);

public enum BunchingSeverity
{
    None = 0,
    Warning = 1,
    Bunched = 2
}

/// <summary>Thresholds of bunching detection (ADR-009).</summary>
/// <param name="WarningRatio">Ratio below this is a warning.</param>
/// <param name="BunchedRatio">Ratio below this is bunched.</param>
/// <param name="AbsoluteDistanceM">Closer than this (both in service) is bunched whatever the ratio.</param>
/// <param name="OpenAfter">Consecutive evaluations at or above Warning before an episode opens.</param>
/// <param name="CloseRatio">An open episode counts as recovering only above this ratio (hysteresis: higher than WarningRatio).</param>
/// <param name="CloseAfter">Consecutive recovering evaluations before the episode closes.</param>
public sealed record BunchingOptions(
    double WarningRatio = 0.5,
    double BunchedRatio = 0.25,
    double AbsoluteDistanceM = 150,
    int OpenAfter = 2,
    double CloseRatio = 0.6,
    int CloseAfter = 2);

/// <summary>
/// One bunching episode of one vehicle pair. <paramref name="EndedAt"/> is null while open.
/// <paramref name="MinRatio"/> is 1 when no ratio was ever observed (the episode was triggered by distance alone).
/// </summary>
public sealed record BunchingEpisode(
    Guid Id,
    int RouteId,
    int DirectionId,
    string LeaderVehicleId,
    string FollowerVehicleId,
    long StartedAt,
    long? EndedAt,
    double MinRatio,
    double MinDistanceM,
    BunchingSeverity MaxSeverity);
