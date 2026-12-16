using System.Text.Json;
using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;

namespace Tursib.Transit.Tests;

public class TransitNetworkBuilderTests
{
    private static readonly GeoPoint Origin = new(45.7972, 24.1521);
    private static readonly DateOnly Day = new(2026, 12, 16);
    private static readonly HashSet<string> Weekday = ["WEEKDAY"];

    private static GeoPoint At(double eastM, double northM) => Geodesy.FromLocal(Origin, new LocalPoint(eastM, northM));

    /// <summary>Fluent helper that collects GTFS rows.</summary>
    private sealed class Feed
    {
        public List<GtfsTripRow> Trips { get; } = [];
        public List<GtfsStopTimeRow> StopTimes { get; } = [];
        public List<GtfsShapePointRow> ShapePoints { get; } = [];
        public List<StopInfo> Stops { get; } = [];

        public Feed Stop(int id, double eastM, double northM)
        {
            Stops.Add(new StopInfo(id, $"Stop {id}", At(eastM, northM)));
            return this;
        }

        public Feed Shape(string id, params (double E, double N)[] points)
        {
            for (var i = 0; i < points.Length; i++)
            {
                var p = At(points[i].E, points[i].N);
                ShapePoints.Add(new GtfsShapePointRow(id, i + 1, p.Lat, p.Lon));
            }
            return this;
        }

        /// <summary>A trip calling at <paramref name="stops"/> every <paramref name="stepMin"/> minutes from <paramref name="start"/>.</summary>
        public Feed Trip(string tripId, int routeId, string? shapeId, string start, int[] stops,
            int directionId = 0, string serviceId = "WEEKDAY", int stepMin = 3)
        {
            Trips.Add(new GtfsTripRow(tripId, routeId, directionId, serviceId, shapeId));
            var t = GtfsTime.ParseSeconds(start);
            for (var i = 0; i < stops.Length; i++)
            {
                var time = GtfsTime.Format(t + i * stepMin * 60);
                StopTimes.Add(new GtfsStopTimeRow(tripId, (i + 1) * 10, stops[i], time, time));
            }
            return this;
        }

        public GtfsSnapshot Snapshot() => new(Trips, StopTimes, ShapePoints, Stops);
    }

    /// <summary>Route 1: four stops 400 m apart on a straight north-bound street, stops 5–8 m off the shape.</summary>
    private static Feed LinearFeed() => new Feed()
        .Stop(1, 6, 0).Stop(2, -5, 400).Stop(3, 8, 800).Stop(4, -6, 1200).Stop(99, 5000, 5000)
        .Shape("S1", (0, -20), (0, 600), (0, 1220));

    [Fact]
    public void StopDistances_AreProjectedOntoTheShape_AndIncrease()
    {
        var feed = LinearFeed().Trip("T1", 1, "S1", "08:00:00", [1, 2, 3, 4]);
        var warnings = new List<string>();

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday, warnings);

        Assert.Empty(warnings);
        var pattern = Assert.Single(net.Patterns.Values);
        Assert.Equal("S1", pattern.ShapeId);
        Assert.Equal([1, 2, 3, 4], pattern.StopIds);
        double[] expected = [20, 420, 820, 1220];
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], pattern.StopDistM[i], 1.0);
        Assert.StartsWith("1-0-", pattern.PatternId);

        // Only stops the day's trips use
        Assert.Equal([1, 2, 3, 4], net.Stops.Keys.Order());
        Assert.Equal(Day, net.ServiceDate);
    }

    [Fact]
    public void Loop_FirstStopEqualsLastStop_GetsZeroAndFullLength()
    {
        // Square loop 500 m a side, starting and ending at stop 1 (the terminus)
        var feed = new Feed()
            .Stop(1, 3, 0).Stop(2, 3, 300).Stop(3, 250, 497).Stop(4, 497, 250).Stop(5, 250, 3)
            .Shape("LOOP", (0, 0), (0, 500), (500, 500), (500, 0), (0, 0))
            .Trip("L1", 7, "LOOP", "06:00:00", [1, 2, 3, 4, 5, 1]);
        var warnings = new List<string>();

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday, warnings);

        Assert.Empty(warnings);
        var p = Assert.Single(net.Patterns.Values);
        var length = net.Shapes["LOOP"].LengthM;
        Assert.Equal(0, p.StopDistM[0], 1.0);
        Assert.Equal(300, p.StopDistM[1], 1.0);
        Assert.Equal(750, p.StopDistM[2], 1.0);
        Assert.Equal(1250, p.StopDistM[3], 1.0);
        Assert.Equal(1750, p.StopDistM[4], 1.0);
        // The terminus lies on the closing segment, 3 m before the end of the shape
        Assert.Equal(length - 3, p.StopDistM[5], 1.0);
        for (var i = 1; i < p.StopDistM.Length; i++)
            Assert.True(p.StopDistM[i] > p.StopDistM[i - 1]);
    }

    [Fact]
    public void Loop_GreedyForwardSearch_WouldSnapTheFirstStopToTheEnd()
    {
        // Why the builder does not place stops greedily: the terminus (3, 0) is 3 m from the
        // start of the loop but 0 m from its closing segment, so a greedy search puts stop 1 at
        // the end of the shape and every later stop after it.
        var shape = new ShapeGeometry("LOOP", [At(0, 0), At(0, 500), At(500, 500), At(500, 0), At(0, 0)]);
        GeoPoint[] stops = [At(3, 0), At(3, 300), At(250, 497), At(3, 0)];

        var greedy = StopDistanceSolver.SolveGreedy(shape, stops);
        Assert.Equal(shape.LengthM - 3, greedy.DistM[1], 1.0);

        var (dist, offset) = StopDistanceSolver.Solve(shape, stops);
        Assert.Equal([0, 300, 750, Math.Round(shape.LengthM - 3)], dist.Select(d => Math.Round(d)));
        Assert.All(offset, o => Assert.True(o < 4));
    }

    [Fact]
    public void OutAndBack_StopsOnTheReturnLeg_DoNotSnapToTheOutboundLeg()
    {
        // Out on x = 0, back on x = 14 (other side of the street). Stops 3 and 4 are on the
        // return side but stop 4 is closer to the outbound leg than the stop 2 it mirrors.
        var feed = new Feed()
            .Stop(1, -3, 0).Stop(2, -3, 500).Stop(3, 17, 700).Stop(4, 6, 300)
            .Shape("OAB", (0, 0), (0, 1000), (14, 1000), (14, -10))
            .Trip("X", 3, "OAB", "07:00:00", [1, 2, 3, 4]);

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday);

        var d = net.Patterns.Values.Single().StopDistM;
        Assert.Equal(0, d[0], 1.0);
        Assert.Equal(500, d[1], 1.0);
        Assert.Equal(1000 + 14 + 300, d[2], 1.0);
        Assert.Equal(1000 + 14 + 700, d[3], 1.0);
    }

    [Fact]
    public void OnlyTripsOfActiveServices_AreKept()
    {
        var feed = LinearFeed()
            .Trip("W1", 1, "S1", "08:00:00", [1, 2, 3, 4])
            .Trip("SAT1", 1, "S1", "09:00:00", [1, 2, 3, 4], serviceId: "SATURDAY")
            .Trip("W2", 1, "S1", "08:30:00", [1, 2, 3, 4]);

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday);

        Assert.Equal(["W1", "W2"], net.Trips.Keys.Order());
        Assert.Equal(["W1", "W2"], net.TripsFor(1, 0).Select(t => t.TripId));
        Assert.Equal([1], net.RouteIds);

        var none = TransitNetworkBuilder.Build(feed.Snapshot(), Day, new HashSet<string>());
        Assert.Empty(none.Trips);
        Assert.Empty(none.Patterns);
        Assert.Empty(none.RouteIds);
    }

    [Fact]
    public void TimesPastMidnight_AreKept_AndTripsAreOrderedByStart()
    {
        var feed = LinearFeed()
            .Trip("LATE", 1, "S1", "24:10:00", [1, 2, 3, 4])
            .Trip("EVENING", 1, "S1", "23:50:00", [1, 2, 3, 4])
            .Trip("BACK", 1, "S1", "23:55:00", [4, 3, 2, 1], directionId: 1);

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday);

        var late = net.Trips["LATE"];
        Assert.Equal(24 * 3600 + 10 * 60, late.StartSec);
        Assert.Equal(24 * 3600 + 19 * 60, late.EndSec);
        Assert.Equal(["EVENING", "LATE"], net.TripsFor(1, 0).Select(t => t.TripId));
        Assert.Equal(["EVENING", "BACK", "LATE"], net.TripsFor(1, null).Select(t => t.TripId));
        Assert.Empty(net.TripsFor(1, 5));
        Assert.Empty(net.TripsFor(42, null));
    }

    [Fact]
    public void StopTimes_AreOrderedByStopSequence()
    {
        var feed = LinearFeed();
        feed.Trips.Add(new GtfsTripRow("SHUF", 1, 0, "WEEKDAY", "S1"));
        feed.StopTimes.AddRange([
            new("SHUF", 30, 3, "08:06:00", "08:06:00"),
            new("SHUF", 1, 1, "08:00:00", "08:00:00"),
            new("SHUF", 40, 4, "08:09:00", "08:09:00"),
            new("SHUF", 2, 2, "08:03:00", "08:03:00")
        ]);

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday);

        Assert.Equal([1, 2, 3, 4], net.PatternOf(net.Trips["SHUF"]).StopIds);
    }

    [Fact]
    public void MissingShape_IsSynthesizedFromStops_WithAWarning()
    {
        var feed = LinearFeed()
            .Trip("NOSHAPE", 1, null, "08:00:00", [1, 2, 3])
            .Trip("BADSHAPE", 1, "GONE", "08:00:00", [1, 2, 4]);
        var warnings = new List<string>();

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday, warnings);

        var noShape = net.PatternOf(net.Trips["NOSHAPE"]);
        Assert.StartsWith("stops:", noShape.ShapeId);
        var synthesized = net.Shapes[noShape.ShapeId];
        Assert.Equal(3, synthesized.Points.Count);
        Assert.Equal(0, noShape.StopDistM[0], 1e-6);
        Assert.Equal(synthesized.LengthM, noShape.StopDistM[^1], 1e-6);

        var badShape = net.PatternOf(net.Trips["BADSHAPE"]);
        Assert.StartsWith("stops:", badShape.ShapeId);
        Assert.NotEqual(noShape.ShapeId, badShape.ShapeId);

        Assert.Contains(warnings, w => w.Contains("no shape_id") && w.Contains(noShape.PatternId));
        Assert.Contains(warnings, w => w.Contains("GONE") && w.Contains("no points"));
        Assert.Contains(warnings, w => w.Contains("GONE") && w.Contains("synthesized"));
    }

    [Fact]
    public void FarStops_AndBadTrips_AreReported()
    {
        var feed = LinearFeed()
            .Trip("FAR", 1, "S1", "08:00:00", [1, 2, 99])
            .Trip("SHORT", 1, "S1", "08:00:00", [1]);
        feed.Trips.Add(new GtfsTripRow("NOTIMES", 1, 0, "WEEKDAY", "S1"));
        feed.StopTimes.AddRange([
            new("NOTIMES", 1, 1, "", ""),
            new("NOTIMES", 2, 2, "xx", "08:00:00"),
            new("NOTIMES", 3, 3, "bad", "bad")
        ]);
        var warnings = new List<string>();

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday, warnings);

        Assert.Equal(["FAR"], net.Trips.Keys);
        Assert.Contains(warnings, w => w.Contains("stop 99") && w.Contains("m from shape S1"));
        Assert.Contains(warnings, w => w.StartsWith("Trip SHORT skipped"));
        Assert.Contains(warnings, w => w.StartsWith("Trip NOTIMES skipped"));
        Assert.Contains(warnings, w => w.StartsWith("Trip NOTIMES: 2 stop time(s) without a valid time"));
    }

    [Fact]
    public void BackwardTimes_AreClamped_WithAWarning()
    {
        var feed = LinearFeed();
        feed.Trips.Add(new GtfsTripRow("BACKWARDS", 1, 0, "WEEKDAY", "S1"));
        feed.StopTimes.AddRange([
            new("BACKWARDS", 1, 1, "08:00:00", "08:01:00"),
            new("BACKWARDS", 2, 2, "08:00:30", "08:00:00"),
            new("BACKWARDS", 3, 3, "08:05:00", "08:05:00")
        ]);
        var warnings = new List<string>();

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday, warnings);

        var trip = net.Trips["BACKWARDS"];
        Assert.Equal([28_800, 28_860, 29_100], trip.ArrSec);
        Assert.Equal([28_860, 28_860, 29_100], trip.DepSec);
        Assert.Contains(warnings, w => w.Contains("BACKWARDS") && w.Contains("clamped"));
    }

    [Fact]
    public void TripsWithTheSameShapeAndStops_ShareAPattern_WithAStableId()
    {
        var feed = LinearFeed()
            .Trip("A", 1, "S1", "08:00:00", [1, 2, 3, 4])
            .Trip("B", 1, "S1", "09:00:00", [1, 2, 3, 4])
            .Trip("C", 1, "S1", "10:00:00", [2, 3, 4]);

        var net1 = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday);
        var net2 = TransitNetworkBuilder.Build(feed.Snapshot(), Day.AddDays(1), Weekday);

        Assert.Equal(2, net1.Patterns.Count);
        Assert.Equal(net1.Trips["A"].PatternId, net1.Trips["B"].PatternId);
        Assert.NotEqual(net1.Trips["A"].PatternId, net1.Trips["C"].PatternId);
        Assert.Equal(net1.Patterns.Keys.Order(), net2.Patterns.Keys.Order());
    }

    [Fact]
    public void CanonicalPattern_IsTheOneWithMostTrips_ThenTheLongest()
    {
        var feed = LinearFeed()
            .Trip("SHORT1", 1, "S1", "07:00:00", [2, 3])
            .Trip("SHORT2", 1, "S1", "07:10:00", [2, 3])
            .Trip("FULL", 1, "S1", "08:00:00", [1, 2, 3, 4])
            .Trip("BACK-SHORT", 1, "S1", "09:00:00", [3, 2], directionId: 1)
            .Trip("BACK-LONG", 1, "S1", "09:30:00", [4, 3, 2, 1], directionId: 1);

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday);

        Assert.Equal([2, 3], net.CanonicalPattern(1, 0)!.StopIds);
        Assert.Equal([4, 3, 2, 1], net.CanonicalPattern(1, 1)!.StopIds);
        Assert.Null(net.CanonicalPattern(1, 2));
        Assert.Null(net.CanonicalPattern(5, 0));
    }

    [Fact]
    public void ScheduledSecAt_InterpolatesByDistanceBetweenStops()
    {
        var feed = LinearFeed();
        feed.Trips.Add(new GtfsTripRow("I", 1, 0, "WEEKDAY", "S1"));
        feed.StopTimes.AddRange([
            new("I", 1, 1, "08:00:00", "08:00:00"),
            new("I", 2, 2, "08:04:00", "08:05:00"),
            new("I", 3, 3, "08:09:00", "08:09:00")
        ]);

        var net = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday);
        var trip = net.Trips["I"];
        var p = net.PatternOf(trip);

        Assert.Equal(trip.StartSec, trip.ScheduledSecAt(p, 0));
        Assert.Equal(trip.StartSec, trip.ScheduledSecAt(p, p.StopDistM[0]));
        Assert.Equal(28_800 + 120, trip.ScheduledSecAt(p, (p.StopDistM[0] + p.StopDistM[1]) / 2), 1e-6);
        Assert.Equal(28_800 + 300, trip.ScheduledSecAt(p, p.StopDistM[1]), 1e-6); // departure from stop 2
        Assert.Equal(28_800 + 300 + 60, trip.ScheduledSecAt(p, p.StopDistM[1] + (p.StopDistM[2] - p.StopDistM[1]) / 4), 1e-6);
        Assert.Equal(trip.EndSec, trip.ScheduledSecAt(p, p.StopDistM[2]));
        Assert.Equal(trip.EndSec, trip.ScheduledSecAt(p, 1e9));
    }

    [Fact]
    public void Dto_RoundTripsThroughJson()
    {
        var feed = LinearFeed()
            .Trip("A", 1, "S1", "08:00:00", [1, 2, 3, 4])
            .Trip("B", 1, "S1", "24:05:00", [4, 3, 2, 1], directionId: 1)
            .Trip("C", 2, null, "09:00:00", [1, 3]);
        var original = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday);

        var json = JsonSerializer.Serialize(original.ToDto(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var dto = JsonSerializer.Deserialize<TransitNetworkDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var copy = TransitNetwork.FromDto(dto);

        Assert.Contains("\"serviceDate\":\"2026-12-16\"", json);
        Assert.Equal(original.ServiceDate, copy.ServiceDate);
        Assert.Equal(original.Stops.Values.OrderBy(s => s.StopId), copy.Stops.Values.OrderBy(s => s.StopId));
        Assert.Equal(original.Shapes.Keys.Order(), copy.Shapes.Keys.Order());
        foreach (var (id, shape) in original.Shapes)
        {
            Assert.Equal(shape.Points, copy.Shapes[id].Points);
            Assert.Equal(shape.LengthM, copy.Shapes[id].LengthM, 1e-9);
        }
        foreach (var (id, p) in original.Patterns)
        {
            var q = copy.Patterns[id];
            Assert.Equal((p.RouteId, p.DirectionId, p.ShapeId), (q.RouteId, q.DirectionId, q.ShapeId));
            Assert.Equal(p.StopIds, q.StopIds);
            Assert.Equal(p.StopDistM, q.StopDistM);
        }
        foreach (var (id, t) in original.Trips)
        {
            var u = copy.Trips[id];
            Assert.Equal((t.RouteId, t.DirectionId, t.ServiceId, t.PatternId), (u.RouteId, u.DirectionId, u.ServiceId, u.PatternId));
            Assert.Equal(t.ArrSec, u.ArrSec);
            Assert.Equal(t.DepSec, u.DepSec);
        }
        Assert.Equal(original.RouteIds, copy.RouteIds);
        Assert.Equal(original.CanonicalPattern(1, 1)!.PatternId, copy.CanonicalPattern(1, 1)!.PatternId);
    }

    [Fact]
    public void FromDto_RejectsInconsistentData()
    {
        var feed = LinearFeed().Trip("A", 1, "S1", "08:00:00", [1, 2, 3, 4]);
        var dto = TransitNetworkBuilder.Build(feed.Snapshot(), Day, Weekday).ToDto();

        Assert.Throws<InvalidDataException>(() => TransitNetwork.FromDto(dto with { Shapes = [] }));
        Assert.Throws<InvalidDataException>(() => TransitNetwork.FromDto(dto with { Stops = [] }));
        Assert.Throws<InvalidDataException>(() => TransitNetwork.FromDto(dto with { Patterns = [] }));
        Assert.Throws<InvalidDataException>(() => TransitNetwork.FromDto(dto with { ServiceDate = "16.12.2026" }));
        Assert.Throws<InvalidDataException>(() => TransitNetwork.FromDto(dto with { SchemaVersion = 99 }));
    }
}
