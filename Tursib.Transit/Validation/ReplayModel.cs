using Tursib.Transit.Geometry;
using Tursib.Transit.Headways;
using Tursib.Transit.Matching;

namespace Tursib.Transit.Validation;

/// <summary>
/// One position of one vehicle, from a recording or from the simulator. There is no declared trip
/// on purpose: both sources go through the same trip inference.
/// </summary>
/// <param name="UnixTime">When the position was taken (not when it was received), unix seconds.</param>
/// <param name="RouteId">GTFS route of the reported line; null when the line is not in the network.</param>
/// <param name="ReportedStop">Name of the next stop according to the source, if it gives one.</param>
/// <param name="TrueTripId">Known only for simulated positions; never shown to the matcher.</param>
public sealed record PositionReport(
    long UnixTime,
    string VehicleId,
    int? RouteId,
    GeoPoint Position,
    string? ReportedStop = null,
    string? TrueTripId = null);

/// <summary>Tuning of a replay and of the measurements made on it.</summary>
/// <param name="ForgetAfterSec">A vehicle silent for longer is forgotten, like the backend twin does.</param>
/// <param name="HeadwayEverySec">How often headways are evaluated for bunching.</param>
/// <param name="HeadwayMaxAgeSec">A vehicle silent for longer is left out of headways.</param>
/// <param name="HeadingMinMoveM">Heading is taken over at least this displacement (GPS noise).</param>
/// <param name="StopZoneM">Half-length of the zone around a stop in which standing still counts as dwell.</param>
/// <param name="StationaryMps">Slower than this between two positions counts as standing.</param>
/// <param name="MovingMps">Faster than this between two positions counts as moving.</param>
/// <param name="MaxSampleGapSec">Positions further apart than this do not describe one continuous run.</param>
public sealed record ReplayOptions(
    int ForgetAfterSec = 120,
    int HeadwayEverySec = 10,
    int HeadwayMaxAgeSec = 60,
    double HeadingMinMoveM = 8,
    double StopZoneM = 40,
    double StationaryMps = 1.0,
    double MovingMps = 1.4,
    int MaxSampleGapSec = 60)
{
    public MatcherOptions Matcher { get; init; } = new();

    public BunchingOptions Bunching { get; init; } = new();
}

/// <summary>Why a position has (or has not) been placed on a trip.</summary>
public enum MatchOutcome
{
    Matched,

    /// <summary>The line is not in the day's network (garage, special service, renamed line).</summary>
    UnknownLine,

    /// <summary>The line exists, but none of its trips is active around this time.</summary>
    OutsideSchedule,

    /// <summary>Further than the matcher's gate from every shape of the line's active trips.</summary>
    OffRoute,

    /// <summary>On a shape of the line, but moving in a direction no active trip allows there.</summary>
    WrongHeading,

    /// <summary>A candidate exists, but the matcher did not hold one (being dropped or picked again).</summary>
    Unsettled
}

/// <summary>One replayed position with the matcher's answer.</summary>
/// <param name="OffsetToRouteM">Distance to the nearest shape of the line's active trips; null when there is none.</param>
/// <param name="TripShared">Another live vehicle was matched to the same trip at this moment.</param>
public sealed record ReplayPoint(
    PositionReport Report,
    int ServiceSec,
    MatchOutcome Outcome,
    TripMatch? Match,
    double? OffsetToRouteM,
    bool TripShared);

/// <summary>Everything a replay produced. Contains vehicle ids: aggregate before publishing.</summary>
/// <param name="Episodes">Bunching episodes (all closed; those still open at the end are closed there).</param>
public sealed record ReplayResult(IReadOnlyList<ReplayPoint> Points, IReadOnlyList<BunchingEpisode> Episodes);
