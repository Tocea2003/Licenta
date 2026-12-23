namespace TursibBackend.Services.Twin;

/// <summary>
/// Compact live view of a matched vehicle, sent over SignalR ("twin" message) and returned by
/// GET /api/twin/vehicles. Trip-level fields are null while the vehicle is not matched yet.
/// </summary>
public sealed record TwinVehicleDto(
    string VehicleId,
    string? TripId,
    int RouteId,
    int? DirectionId,
    double Lat,
    double Lon,
    double? DistanceAlongM,
    double? Progress,
    double? DelaySec,
    int? NextStopId,
    string? Status,
    long Timestamp)
{
    public static TwinVehicleDto From(VehicleTwin twin) => new(
        twin.VehicleId,
        twin.Match?.TripId,
        twin.RouteId,
        twin.DirectionId,
        twin.Position.Latitude,
        twin.Position.Longitude,
        twin.Match?.DistanceAlongM,
        twin.Match?.Progress,
        twin.Match?.DelaySec,
        twin.Match?.NextStopId,
        twin.Position.Status,
        twin.UnixTime);
}

/// <summary>
/// Predicted arrival of one vehicle at a stop: the scheduled arrival (seconds since the start of
/// the trip's service day) plus the vehicle's current delay. The controller adds the ETA against "now";
/// <c>DayOffsetSec</c> is 86 400 for a trip of yesterday that is still under way.
/// </summary>
public sealed record StopPrediction(
    string VehicleId,
    string TripId,
    int RouteId,
    int? DirectionId,
    int StopId,
    int StopIndex,
    int ScheduledArrivalSec,
    double DelaySec,
    double PredictedArrivalSec,
    int DayOffsetSec = 0);

/// <summary>Time–distance data for a route/direction, for the stage-4D Marey chart.</summary>
public sealed record RouteTrajectoriesDto(
    int RouteId,
    int DirectionId,
    string? ServiceDate,
    double ShapeLengthM,
    IReadOnlyList<CanonicalStopDto> Stops,
    IReadOnlyList<VehicleTrajectoryDto> Vehicles,
    IReadOnlyList<ScheduledTripDto> Scheduled);

/// <summary>A stop of the canonical pattern with its distance along the shape.</summary>
public sealed record CanonicalStopDto(int StopId, string Name, double DistanceAlongM);

/// <summary>The observed path of one vehicle as (unix time, distance along shape) points.</summary>
public sealed record VehicleTrajectoryDto(string VehicleId, string? TripId, IReadOnlyList<TrajectorySample> Points);

/// <summary>A scheduled trip as (seconds since service-day start, distance along shape) points at each stop.</summary>
public sealed record ScheduledTripDto(string TripId, IReadOnlyList<SchedulePointDto> Points);

public sealed record SchedulePointDto(int ServiceSec, double DistanceAlongM);
