using Tursib.Transit.Network;

namespace Tursib.Transit.Gtfs;

/// <summary>A trips.txt row. <paramref name="DirectionId"/> is 0 when the feed leaves it empty.</summary>
public sealed record GtfsTripRow(string TripId, int RouteId, int DirectionId, string ServiceId, string? ShapeId);

/// <summary>A stop_times.txt row; times are GTFS "H:MM:SS" strings and may pass 24:00:00.</summary>
public sealed record GtfsStopTimeRow(string TripId, int StopSequence, int StopId, string ArrivalTime, string DepartureTime);

/// <summary>A shapes.txt row.</summary>
public sealed record GtfsShapePointRow(string ShapeId, int Sequence, double Lat, double Lon);

/// <summary>
/// The raw GTFS rows the network builder needs, independent of where they came from
/// (EF in the backend, a zip or JSON elsewhere). It may contain more trips than run on the
/// service date; the builder filters them by the active service ids.
/// </summary>
public sealed record GtfsSnapshot(
    IReadOnlyList<GtfsTripRow> Trips,
    IReadOnlyList<GtfsStopTimeRow> StopTimes,
    IReadOnlyList<GtfsShapePointRow> ShapePoints,
    IReadOnlyList<StopInfo> Stops);
