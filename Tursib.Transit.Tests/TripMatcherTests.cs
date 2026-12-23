using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;

namespace Tursib.Transit.Tests;

public class TripMatcherTests
{
    private static readonly GeoPoint Origin = new(45.7972, 24.1521);
    private static readonly DateOnly Day = new(2026, 12, 16);
    private static readonly HashSet<string> Weekday = ["WEEKDAY"];

    private static GeoPoint At(double eastM, double northM) => Geodesy.FromLocal(Origin, new LocalPoint(eastM, northM));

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

        public Feed Trip(string tripId, int routeId, string? shapeId, int startSec, int[] stops,
            int directionId = 0, int runSec = 60, string serviceId = "WEEKDAY")
        {
            Trips.Add(new GtfsTripRow(tripId, routeId, directionId, serviceId, shapeId));
            for (var i = 0; i < stops.Length; i++)
            {
                var time = GtfsTime.Format(startSec + i * runSec);
                StopTimes.Add(new GtfsStopTimeRow(tripId, (i + 1) * 10, stops[i], time, time));
            }
            return this;
        }

        public TransitNetwork Build() => TransitNetworkBuilder.Build(new GtfsSnapshot(Trips, StopTimes, ShapePoints, Stops), Day, Weekday);
    }

    private static readonly int[] NorthStops = [100, 101, 102, 103];
    private static readonly int[] SouthStops = [103, 102, 101, 100];

    /// <summary>Four stops 400 m apart on a straight street; S1 runs north, S2 runs south.</summary>
    private static Feed Street() => new Feed()
        .Stop(100, 0, 0).Stop(101, 0, 400).Stop(102, 0, 800).Stop(103, 0, 1200)
        .Shape("S1", (0, -20), (0, 1220))
        .Shape("S2", (0, 1220), (0, -20));

    private static VehicleObservation Obs(string vehicleId, int routeId, int? dir, string? declared,
        double eastM, double northM, double? heading, double speedKmh, long serviceSec) =>
        new(vehicleId, routeId, dir, declared, At(eastM, northM), heading, speedKmh, serviceSec);

    private static readonly MatcherOptions Opts = new();

    // --- Declared --------------------------------------------------------------

    [Fact]
    public void DeclaredTrip_IsUsed_WithTheRightDelay()
    {
        var net = Street().Trip("A", 1, "S1", 600, NorthStops).Build();
        var matcher = new TripMatcher(Opts);

        // At stop 101 (scheduled departure 660 s), observed 40 s late.
        var match = matcher.Update(Obs("v1", 1, 0, "A", 0, 400, heading: 0, speedKmh: 20, serviceSec: 700), net, 700);

        Assert.NotNull(match);
        Assert.Equal("A", match!.TripId);
        Assert.Equal(MatchMethod.Declared, match.Method);
        Assert.Equal(40, match.DelaySec, 2.0);
        Assert.Equal(0, match.DirectionId);
        Assert.Equal(0, match.OffsetM, 1.0);
    }

    [Fact]
    public void DeclaredTrip_WithWrongGeometry_IsRejected_AndCounted()
    {
        var net = Street().Trip("A", 1, "S1", 600, NorthStops).Build();
        var matcher = new TripMatcher(Opts);

        // Declares A but is 5 km off the shape → declared rejected, no other candidate fits.
        var match = matcher.Update(Obs("v1", 1, 0, "A", 5000, 400, heading: 0, speedKmh: 20, serviceSec: 700), net, 700);

        Assert.Null(match);
        Assert.Equal(1, matcher.DeclaredMismatches);
    }

    // --- Inference -------------------------------------------------------------

    [Fact]
    public void Inference_PicksTheTripWhoseScheduleFitsTheTime()
    {
        var net = Street()
            .Trip("A", 1, "S1", 600, NorthStops)
            .Trip("B", 1, "S1", 1200, NorthStops)
            .Build();

        // Near A's schedule (stop 101 at 660 s) → A.
        var early = new TripMatcher(Opts).Update(Obs("v1", 1, 0, null, 0, 400, 0, 20, 700), net, 700);
        // Near B's schedule (stop 101 at 1260 s) → B.
        var late = new TripMatcher(Opts).Update(Obs("v2", 1, 0, null, 0, 400, 0, 20, 1260), net, 1260);

        Assert.Equal("A", early!.TripId);
        Assert.Equal(MatchMethod.Inferred, early.Method);
        Assert.Equal("B", late!.TripId);
    }

    [Fact]
    public void TwoDirectionsOnTheSameStreet_AreToldApartByHeading()
    {
        var net = Street()
            .Trip("N", 1, "S1", 600, NorthStops, directionId: 0)
            .Trip("S", 1, "S2", 600, SouthStops, directionId: 1)
            .Build();

        // Same place, same time; only the heading differs. DirectionId is not declared.
        var north = new TripMatcher(Opts).Update(Obs("v1", 1, null, null, 0, 400, heading: 0, speedKmh: 20, 660), net, 660);
        var south = new TripMatcher(Opts).Update(Obs("v2", 1, null, null, 0, 400, heading: 180, speedKmh: 20, 660), net, 660);

        Assert.Equal("N", north!.TripId);
        Assert.Equal(0, north.DirectionId);
        Assert.Equal("S", south!.TripId);
        Assert.Equal(1, south.DirectionId);
    }

    [Fact]
    public void NullDirection_StillMatches()
    {
        var net = Street().Trip("A", 1, "S1", 600, NorthStops).Build();

        var match = new TripMatcher(Opts).Update(Obs("v1", 1, null, null, 0, 400, 0, 20, 660), net, 660);

        Assert.NotNull(match);
        Assert.Equal("A", match!.TripId);
        Assert.Equal(0, match.DirectionId);
    }

    // --- Hysteresis ------------------------------------------------------------

    [Fact]
    public void GpsJitter_DoesNotFlipTheMatchedTrip()
    {
        // Two trips on the same pattern, 5 min apart; the vehicle really runs A.
        var net = Street()
            .Trip("A", 1, "S1", 600, NorthStops)
            .Trip("B", 1, "S1", 900, NorthStops)
            .Build();
        var matcher = new TripMatcher(Opts);

        // Progress north along A on schedule, with +/- 40 m lateral GPS jitter each fix.
        double[] jitter = [40, -40, 35, -38, 25, -40, 40, -30, 20, -40];
        for (var i = 0; i < jitter.Length; i++)
        {
            var north = i * 120.0;             // metres north from stop 100
            var serviceSec = 600 + i * 30;     // A departs stop 100 at 600 s
            var match = matcher.Update(Obs("v1", 1, 0, null, jitter[i], north, heading: 0, speedKmh: 20, serviceSec), net, serviceSec);
            Assert.NotNull(match);
            Assert.Equal("A", match!.TripId);
        }
    }

    // --- Trip hand-over --------------------------------------------------------

    [Fact]
    public void AfterATripEnds_TheVehicleMovesToItsNextTrip()
    {
        // Outbound A (north) then inbound C (south), same physical vehicle.
        var net = Street()
            .Trip("A", 1, "S1", 600, NorthStops, directionId: 0)
            .Trip("C", 1, "S2", 900, SouthStops, directionId: 1)
            .Build();
        var matcher = new TripMatcher(Opts);

        // Northbound on A.
        Assert.Equal("A", matcher.Update(Obs("v1", 1, null, null, 0, 0, 0, 20, 600), net, 600)!.TripId);
        Assert.Equal("A", matcher.Update(Obs("v1", 1, null, null, 0, 800, 0, 20, 720), net, 720)!.TripId);

        // Now southbound, well past A's scheduled end → A is finished, C fits (and A fails the heading gate).
        var handover = matcher.Update(Obs("v1", 1, null, null, 0, 700, heading: 180, speedKmh: 20, serviceSec: 950), net, 950);

        Assert.NotNull(handover);
        Assert.Equal("C", handover!.TripId);
        Assert.Equal(1, handover.DirectionId);
        Assert.Equal(MatchMethod.Inferred, handover.Method);
    }

    // --- One vehicle per trip --------------------------------------------------

    [Fact]
    public void ABusStandingMidRoute_IsNotTurnedRound()
    {
        // S passes stop 101 at 900 s. A northbound bus held up there from 660 s fits S better and
        // better, but standing still says nothing about its direction.
        var net = Street()
            .Trip("N", 1, "S1", 600, NorthStops, directionId: 0)
            .Trip("S", 1, "S2", 780, SouthStops, directionId: 1)
            .Build();
        var matcher = new TripMatcher(Opts);
        for (var t = 600; t < 660; t += 5)
            matcher.Update(Obs("v1", 1, null, null, 0, (t - 600) / 60.0 * 400, heading: 0, speedKmh: 24, t), net, t);

        for (var t = 660; t <= 900; t += 5)
            Assert.Equal("N", matcher.Update(Obs("v1", 1, null, null, 0, 400, heading: 0, speedKmh: 0, t), net, t)!.TripId);

        // Driving south is evidence: the bus is lost on N first, then matched on S.
        TripMatch? match = null;
        for (var t = 905; t <= 930; t += 5)
            match = matcher.Update(Obs("v1", 1, null, null, 0, 400 - (t - 900) / 60.0 * 400, heading: 180, speedKmh: 24, t), net, t);
        Assert.Equal("S", match!.TripId);
    }

    [Fact]
    public void AVehicleThatChangesLine_LeavesTheOldLinesTrip()
    {
        // Both lines share the street; the position alone still fits the held trip of line 1.
        var net = Street()
            .Trip("A", 1, "S1", 600, NorthStops)
            .Trip("B", 2, "S1", 600, NorthStops)
            .Build();
        var matcher = new TripMatcher(Opts);
        Assert.Equal("A", matcher.Update(Obs("v1", 1, 0, null, 0, 100, 0, 24, 615), net, 615)!.TripId);

        var match = matcher.Update(Obs("v1", 2, 0, null, 0, 133, 0, 24, 620), net, 620);
        Assert.Equal("B", match!.TripId);
        Assert.Equal(2, match.RouteId);

        // The old trip is free again for another vehicle.
        Assert.Equal("A", matcher.Update(Obs("v2", 1, 0, null, 0, 133, 0, 24, 620), net, 620)!.TripId);
    }

    [Fact]
    public void TwoVehicles_NeverHoldTheSameTrip()
    {
        var net = Street()
            .Trip("A", 1, "S1", 600, NorthStops)
            .Trip("B", 1, "S1", 660, NorthStops)
            .Build();
        var matcher = new TripMatcher(Opts);

        // Same place and time: A fits best, but once v1 holds it v2 must take the next-best trip.
        var m1 = matcher.Update(Obs("v1", 1, 0, null, 0, 400, 0, 20, 660), net, 660);
        var m2 = matcher.Update(Obs("v2", 1, 0, null, 0, 400, 0, 20, 660), net, 660);

        Assert.Equal("A", m1!.TripId);
        Assert.Equal("B", m2!.TripId);
        Assert.NotEqual(m1.TripId, m2.TripId);
    }

    // --- Lost ------------------------------------------------------------------

    [Fact]
    public void OffRoute_ReturnsNull_AndTheVehicleIsLostAfterTheMissBudget()
    {
        var net = Street().Trip("A", 1, "S1", 600, NorthStops).Build();
        var matcher = new TripMatcher(new MatcherOptions(LostAfterMisses: 3));

        Assert.Equal("A", matcher.Update(Obs("v1", 1, 0, null, 0, 400, 0, 20, 660), net, 660)!.TripId);

        // Three consecutive off-route fixes (5 km east, same latitude so the distance does not creep).
        Assert.NotNull(matcher.Update(Obs("v1", 1, 0, null, 5000, 400, 0, 20, 666), net, 666)); // miss 1, kept
        Assert.NotNull(matcher.Update(Obs("v1", 1, 0, null, 5000, 400, 0, 20, 672), net, 672)); // miss 2, kept
        Assert.Null(matcher.Update(Obs("v1", 1, 0, null, 5000, 400, 0, 20, 678), net, 678));     // miss 3, lost
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANonFinitePosition_IsNotMatched_AndDoesNotMoveTheVehicle(bool declared)
    {
        var net = Tursib.Transit.Experiments.SyntheticNetwork.Line(stops: 20);
        var trip = net.Trips[Tursib.Transit.Experiments.SyntheticNetwork.TripIdAt(8 * 3600)];
        var pattern = net.PatternOf(trip);
        var matcher = new TripMatcher(new MatcherOptions());

        TripMatch? Report(double distM, GeoPoint? position = null)
        {
            var sec = (int)trip.ScheduledSecAt(pattern, distM);
            return matcher.Update(new VehicleObservation("bus", trip.RouteId, 0, declared ? trip.TripId : null,
                position ?? net.ShapeOf(pattern).PointAt(distM), 0, 20, 1_800_000_000 + sec), net, sec);
        }

        Assert.Equal(trip.TripId, Report(5000)!.TripId);
        Assert.Null(Report(5020, new GeoPoint(double.NaN, 24.15)));
        Assert.Equal(5040, Report(5040)!.DistanceAlongM, 1.0);
    }
}
