using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Tests;

public class SimulationEngineTests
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

        /// <summary>A trip calling at <paramref name="stops"/>, <paramref name="runSec"/> between stops, 0 scheduled dwell.</summary>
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

    /// <summary>Straight 12-stop line, stops 400 m apart heading north on route 1.</summary>
    private static Feed Line12()
    {
        var feed = new Feed();
        for (var i = 0; i < 12; i++)
            feed.Stop(100 + i, 0, i * 400);
        feed.Shape("L", (0, -20), (0, 12 * 400));
        return feed;
    }

    private static int[] Line12Stops() => Enumerable.Range(100, 12).ToArray();

    private static SimulationScenario Scenario(IReadOnlyList<int> routes, params Perturbation[] perturbations) =>
        new(routes, DirectionId: null, StartSec: 0, EndSec: 3 * 3600, perturbations);

    // --- Determinism ---------------------------------------------------------

    [Fact]
    public void SameSeed_ProducesIdenticalStopEvents()
    {
        var net = Line12().Trip("T1", 1, "L", 600, Line12Stops()).Build();
        var sc = Scenario([1]);
        var opt = new SimulationOptions(Seed: 42);

        var a = new SimulationEngine(net, sc, opt).RunToEnd();
        var b = new SimulationEngine(net, sc, opt).RunToEnd();

        Assert.Equal(a.StopEvents, b.StopEvents);
        Assert.Equal(a.Trajectories.Count, b.Trajectories.Count);
        foreach (var (trip, samples) in a.Trajectories)
            Assert.Equal(samples, b.Trajectories[trip]);
    }

    [Fact]
    public void DifferentSeed_ChangesTheRun()
    {
        var net = Line12().Trip("T1", 1, "L", 600, Line12Stops()).Build();
        var sc = Scenario([1]);

        var a = new SimulationEngine(net, sc, new SimulationOptions(Seed: 1)).RunToEnd();
        var b = new SimulationEngine(net, sc, new SimulationOptions(Seed: 2)).RunToEnd();

        Assert.NotEqual(a.StopEvents, b.StopEvents);
    }

    // --- Correctness ---------------------------------------------------------

    [Fact]
    public void EveryTrip_VisitsAllStopsInOrder_AndNeverLeavesStop0Early()
    {
        var net = Line12()
            .Trip("A", 1, "L", 600, Line12Stops())
            .Trip("B", 1, "L", 900, Line12Stops())
            .Build();
        var result = new SimulationEngine(net, Scenario([1]), new SimulationOptions(Seed: 3)).RunToEnd();

        foreach (var trip in new[] { "A", "B" })
        {
            var events = result.StopEvents.Where(e => e.TripId == trip).OrderBy(e => e.ArrSec).ToList();
            Assert.Equal(12, events.Count);
            Assert.Equal(Enumerable.Range(0, 12), events.Select(e => e.StopIndex));
            Assert.Equal(Line12Stops(), events.Select(e => e.StopId));
            for (var i = 1; i < events.Count; i++)
            {
                Assert.True(events[i].ArrSec >= events[i - 1].DepSec - 1e-6, "arrival after previous departure");
                Assert.True(events[i].DepSec >= events[i].ArrSec - 1e-6, "departure after arrival");
            }
            // Stop 0 leaves exactly at the scheduled departure, never before.
            var trip0 = net.Trips[trip];
            Assert.Equal(trip0.DepSec[0], events[0].DepSec, 1e-6);
        }
    }

    [Fact]
    public void BeforeScheduledDeparture_NoVehicleIsOnTheRoad()
    {
        var net = Line12().Trip("A", 1, "L", 600, Line12Stops()).Build();
        var engine = new SimulationEngine(net, Scenario([1]), new SimulationOptions(Seed: 1));

        engine.Step(600 - 10);
        Assert.Empty(engine.Vehicles);

        engine.Step(60); // past the scheduled start
        var v = Assert.Single(engine.Vehicles);
        Assert.Equal("route_1_bus_0", v.VehicleId);
        Assert.Equal("A", v.TripId);
    }

    [Fact]
    public void Positions_LieOnTheShape_AndSpeedStaysBelowTheValidatorLimit()
    {
        var net = Line12()
            .Trip("A", 1, "L", 600, Line12Stops())
            .Trip("B", 1, "L", 840, Line12Stops())
            .Build();
        var engine = new SimulationEngine(net, Scenario([1]), new SimulationOptions(Seed: 7));

        var checkedMoving = false;
        for (var t = 0; t < 3 * 3600; t += 1)
        {
            engine.Step(1);
            foreach (var v in engine.Vehicles)
            {
                var pattern = net.Trips[v.TripId] is { } trip ? net.PatternOf(trip) : null;
                Assert.NotNull(pattern);
                var shape = net.ShapeOf(pattern!);
                var proj = shape.Project(v.Position);
                Assert.True(proj.OffsetM < 2.0, $"position {proj.OffsetM:F2} m off the shape");
                Assert.True(v.SpeedMps * 3.6 <= PositionSpeedCap, $"speed {v.SpeedMps * 3.6:F1} km/h");
                if (v.SpeedMps > 0.1) checkedMoving = true;
            }
        }
        Assert.True(checkedMoving, "expected at least one moving sample");
    }

    private const double PositionSpeedCap = 120.0;

    [Fact]
    public void PositionsStayOnALoopShape()
    {
        // Square loop 500 m a side; the terminus is on the closing segment.
        var feed = new Feed()
            .Stop(1, 3, 0).Stop(2, 3, 300).Stop(3, 250, 497).Stop(4, 497, 250).Stop(5, 250, 3)
            .Shape("LOOP", (0, 0), (0, 500), (500, 500), (500, 0), (0, 0))
            .Trip("Lp", 7, "LOOP", 600, [1, 2, 3, 4, 5, 1]);
        var net = feed.Build();
        var engine = new SimulationEngine(net, new SimulationScenario([7], null, 0, 3 * 3600, []), new SimulationOptions(Seed: 2));

        var pattern = net.PatternOf(net.Trips["Lp"]);
        var shape = net.ShapeOf(pattern);
        for (var t = 0; t < 3 * 3600; t += 2)
        {
            engine.Step(2);
            foreach (var v in engine.Vehicles)
                Assert.True(shape.Project(v.Position).OffsetM < 2.0);
        }
    }

    // --- Perturbations -------------------------------------------------------

    [Fact]
    public void CancelTrip_RemovesItsVehicle()
    {
        var net = Line12()
            .Trip("A", 1, "L", 600, Line12Stops())
            .Trip("B", 1, "L", 900, Line12Stops())
            .Build();

        var baseline = new SimulationEngine(net, Scenario([1]), new SimulationOptions(Seed: 1)).RunToEnd();
        var cancelled = new SimulationEngine(net, Scenario([1], new CancelTrip("B")), new SimulationOptions(Seed: 1)).RunToEnd();

        Assert.Equal(["A", "B"], Trips(baseline));
        Assert.Equal(["A"], Trips(cancelled));
    }

    [Fact]
    public void ExtraTrip_AddsAShiftedCopyOfItsTemplate()
    {
        var net = Line12().Trip("A", 1, "L", 600, Line12Stops()).Build();

        var baseline = new SimulationEngine(net, Scenario([1]), new SimulationOptions(Seed: 1)).RunToEnd();
        var withExtra = new SimulationEngine(net, Scenario([1], new ExtraTrip("A", 600)), new SimulationOptions(Seed: 1)).RunToEnd();

        Assert.Equal(["A"], Trips(baseline));
        Assert.Equal(2, Trips(withExtra).Count);
        var extraTrip = Trips(withExtra).Single(t => t != "A");
        // The copy starts 600 s after the template's first departure.
        var extraStart = withExtra.StopEvents.Where(e => e.TripId == extraTrip).Min(e => e.DepSec);
        Assert.Equal(1200, extraStart, 1e-6);
    }

    // --- Bunching ------------------------------------------------------------

    [Fact]
    public void DelayInjection_WithNoControl_MakesTheFollowerBunchWithTheLeader()
    {
        const int headway = 300;
        var downstreamStop = Line12Stops()[10]; // near the end of the line

        var bunchedSeeds = 0;
        const int seeds = 20;
        for (var seed = 1; seed <= seeds; seed++)
        {
            var net = Line12()
                .Trip("LEAD", 1, "L", 600, Line12Stops())
                .Trip("FOLLOW", 1, "L", 600 + headway, Line12Stops())
                .Build();

            // Delay the leader heavily mid-route; the follower (undelayed) catches up.
            var sc = Scenario([1], new DelayInjection("LEAD", 4, 240));
            var result = new SimulationEngine(net, sc, new SimulationOptions(Seed: seed)).RunToEnd();

            var lead = result.StopEvents.Single(e => e.TripId == "LEAD" && e.StopId == downstreamStop);
            var follow = result.StopEvents.Single(e => e.TripId == "FOLLOW" && e.StopId == downstreamStop);
            var realizedHeadway = follow.DepSec - lead.DepSec;
            if (realizedHeadway < 0.3 * headway) bunchedSeeds++;
        }

        Assert.True(bunchedSeeds > seeds / 2, $"expected bunching in most seeds, got {bunchedSeeds}/{seeds}");
    }

    [Fact]
    public void NoDelay_KeepsTheScheduledHeadwayRoughly()
    {
        const int headway = 300;
        var downstreamStop = Line12Stops()[10];
        var net = Line12()
            .Trip("LEAD", 1, "L", 600, Line12Stops())
            .Trip("FOLLOW", 1, "L", 600 + headway, Line12Stops())
            .Build();

        var result = new SimulationEngine(net, Scenario([1]), new SimulationOptions(Seed: 5)).RunToEnd();
        var lead = result.StopEvents.Single(e => e.TripId == "LEAD" && e.StopId == downstreamStop);
        var follow = result.StopEvents.Single(e => e.TripId == "FOLLOW" && e.StopId == downstreamStop);
        var realized = follow.DepSec - lead.DepSec;

        Assert.True(realized > 0.6 * headway, $"headway collapsed without a delay: {realized:F0}s");
    }

    private static List<string> Trips(SimulationResult r) =>
        r.StopEvents.Select(e => e.TripId).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
}
