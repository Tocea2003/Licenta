using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;

namespace Tursib.Transit.Experiments;

/// <summary>
/// A synthetic, perfectly regular line used for controlled experiments and tests: one route
/// and direction, stops evenly spaced along a straight northbound shape, and trips leaving at a
/// constant headway. It exists because real GTFS timetables mix patterns and headways, which
/// makes it hard to see the effect of a control; here the only irregularity is what the
/// simulation and the injected perturbations create.
/// </summary>
public static class SyntheticNetwork
{
    public const int RouteId = 1;
    public const int FirstStopId = 100;

    private static readonly GeoPoint Origin = new(45.7972, 24.1521);
    private static readonly DateOnly Day = new(2026, 12, 16);

    /// <summary>Id of the trip leaving at <paramref name="startSec"/> (<c>T0700</c> for 07:00:00).</summary>
    public static string TripIdAt(int startSec) => $"T{startSec / 3600:00}{startSec / 60 % 60:00}{startSec % 60:00}";

    /// <summary>
    /// Builds the line. <paramref name="runSec"/> is the scheduled running time between two
    /// stops (scheduled dwell is 0); trips leave every <paramref name="headwaySec"/> from
    /// <paramref name="firstStartSec"/> until <paramref name="lastStartSec"/> inclusive.
    /// </summary>
    public static TransitNetwork Line(
        int stops = 12,
        int headwaySec = 600,
        int firstStartSec = 6 * 3600,
        int lastStartSec = 11 * 3600,
        double stopSpacingM = 400,
        int runSec = 70)
    {
        if (stops < 3) throw new ArgumentOutOfRangeException(nameof(stops), "At least 3 stops.");
        if (headwaySec <= 0) throw new ArgumentOutOfRangeException(nameof(headwaySec));

        GeoPoint At(double northM) => Geodesy.FromLocal(Origin, new LocalPoint(0, northM));

        var stopInfos = Enumerable.Range(0, stops)
            .Select(i => new StopInfo(FirstStopId + i, $"Stop {i + 1}", At(i * stopSpacingM)))
            .ToList();

        var shapePoints = new List<GtfsShapePointRow>();
        var first = At(-20);
        var last = At((stops - 1) * stopSpacingM + 20);
        shapePoints.Add(new GtfsShapePointRow("L", 1, first.Lat, first.Lon));
        shapePoints.Add(new GtfsShapePointRow("L", 2, last.Lat, last.Lon));

        var trips = new List<GtfsTripRow>();
        var stopTimes = new List<GtfsStopTimeRow>();
        for (var start = firstStartSec; start <= lastStartSec; start += headwaySec)
        {
            var id = TripIdAt(start);
            trips.Add(new GtfsTripRow(id, RouteId, 0, "WEEKDAY", "L"));
            for (var i = 0; i < stops; i++)
            {
                var time = GtfsTime.Format(start + i * runSec);
                stopTimes.Add(new GtfsStopTimeRow(id, (i + 1) * 10, FirstStopId + i, time, time));
            }
        }

        return TransitNetworkBuilder.Build(
            new GtfsSnapshot(trips, stopTimes, shapePoints, stopInfos), Day, new HashSet<string> { "WEEKDAY" });
    }
}
