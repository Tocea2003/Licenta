using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Headways;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;

namespace Tursib.Transit.Tests;

/// <summary>
/// A straight street with six stops 500 m apart (ids 100..105). Route 1 direction 0 runs north on
/// S1, direction 1 runs south on S2; trips take 120 s per stop (~4.17 m/s) and start every 200 s.
/// </summary>
internal static class HeadwayFixture
{
    public static readonly GeoPoint Origin = new(45.7972, 24.1521);
    public static readonly DateOnly Day = new(2026, 12, 16);
    public const double SpeedMps = 500.0 / 120.0;
    public const int T1 = 28800, T2 = 29000, T3 = 29200;

    public static readonly int[] North = [100, 101, 102, 103, 104, 105];

    private static GeoPoint At(double eastM, double northM) => Geodesy.FromLocal(Origin, new LocalPoint(eastM, northM));

    public sealed class Feed
    {
        public List<GtfsTripRow> Trips { get; } = [];
        public List<GtfsStopTimeRow> StopTimes { get; } = [];
        public List<GtfsShapePointRow> ShapePoints { get; } = [];
        public List<StopInfo> Stops { get; } = [];

        public Feed Stop(int id, double northM)
        {
            Stops.Add(new StopInfo(id, $"Stop {id}", At(0, northM)));
            return this;
        }

        public Feed Shape(string id, double fromNorth, double toNorth)
        {
            var p1 = At(0, fromNorth);
            var p2 = At(0, toNorth);
            ShapePoints.Add(new GtfsShapePointRow(id, 1, p1.Lat, p1.Lon));
            ShapePoints.Add(new GtfsShapePointRow(id, 2, p2.Lat, p2.Lon));
            return this;
        }

        public Feed Trip(string tripId, int routeId, string shapeId, int startSec, int[] stops, int directionId = 0, int runSec = 120)
        {
            Trips.Add(new GtfsTripRow(tripId, routeId, directionId, "WEEKDAY", shapeId));
            for (var i = 0; i < stops.Length; i++)
            {
                var time = GtfsTime.Format(startSec + i * runSec);
                StopTimes.Add(new GtfsStopTimeRow(tripId, (i + 1) * 10, stops[i], time, time));
            }
            return this;
        }

        public TransitNetwork Build() =>
            TransitNetworkBuilder.Build(new GtfsSnapshot(Trips, StopTimes, ShapePoints, Stops), Day, new HashSet<string> { "WEEKDAY" });
    }

    /// <summary>Three northbound trips (T1..T3) and one southbound (S1T) on route 1.</summary>
    public static Feed Street()
    {
        var f = new Feed();
        for (var i = 0; i < 6; i++) f.Stop(100 + i, i * 500);
        return f.Shape("S1", -20, 2520).Shape("S2", 2520, -20)
            .Trip("T1", 1, "S1", T1, North)
            .Trip("T2", 1, "S1", T2, North)
            .Trip("T3", 1, "S1", T3, North)
            .Trip("S1T", 1, "S2", T1, North.Reverse().ToArray(), directionId: 1);
    }

    public static TripMatch Match(TransitNetwork net, string vehicleId, string tripId, double distM, long unix = 0)
    {
        var trip = net.Trips[tripId];
        var pattern = net.PatternOf(trip);
        return new TripMatch(vehicleId, tripId, trip.RouteId, trip.DirectionId, pattern.PatternId,
            distM, net.ShapeOf(pattern).LengthM, 1, pattern.StopIds[1], 0, 0, MatchMethod.Declared, unix);
    }

    public static VehicleProgress Vehicle(TransitNetwork net, string vehicleId, string tripId, double distM) =>
        new(vehicleId, Match(net, vehicleId, tripId, distM), distM);

    /// <summary>A vehicle that has been moving at the schedule speed since 0 m: at <paramref name="distNowM"/> at <paramref name="now"/>.</summary>
    public static ITrajectory Steady(double distNowM, long now, double speedMps = SpeedMps)
    {
        var start = now - distNowM / speedMps;
        return new PolylineTrajectory([(start, 0.0), ((double)now, distNowM)]);
    }
}
