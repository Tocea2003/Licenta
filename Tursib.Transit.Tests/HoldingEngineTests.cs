using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Tests;

public class HoldingEngineTests
{
    /// <summary>Holds every vehicle that reaches the given stop index for a fixed time.</summary>
    private sealed class FixedHoldAt(int stopIndex, double holdSec) : IHoldingPolicy
    {
        public double HoldSeconds(HoldingContext ctx) => ctx.StopIndex == stopIndex ? holdSec : 0;
    }

    private static SimulationScenario Window(int from, int to, params Perturbation[] perturbations) =>
        new([SyntheticNetwork.RouteId], 0, from, to, perturbations, HorizonSec: to + 3 * 3600);

    // --- The engine honours a hold -----------------------------------------------

    [Fact]
    public void AHold_ExtendsTheDeparture_ByExactlyTheHold_AndShiftsEverythingDownstream()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 600);
        var sc = Window(0, 3600);
        var opt = new SimulationOptions(Seed: 5);

        var free = new SimulationEngine(net, sc, opt).RunToEnd();
        var held = new SimulationEngine(net, sc, opt, new FixedHoldAt(4, 100)).RunToEnd();

        var a = free.StopEvents.Single(e => e.StopIndex == 4);
        var b = held.StopEvents.Single(e => e.StopIndex == 4);

        Assert.Equal(a.ArrSec, b.ArrSec, 1e-9);                       // same arrival (earlier stops unchanged)
        Assert.Equal(100, b.HoldSec, 1e-9);                           // recorded on the stop event
        Assert.Equal((a.DepSec - a.ArrSec) + 100, b.DepSec - b.ArrSec, 1e-9); // departure = arrival + boarding + hold
        Assert.Equal(0, a.HoldSec);

        // Every later stop is exactly 100 s later: the travel-time draws do not depend on the hold.
        foreach (var later in free.StopEvents.Where(e => e.StopIndex > 4))
        {
            var other = held.StopEvents.Single(e => e.StopIndex == later.StopIndex);
            Assert.Equal(later.ArrSec + 100, other.ArrSec, 1e-9);
        }

        var record = Assert.Single(held.Holds);
        Assert.Equal(100, record.HoldSec);
        Assert.Equal(b.StopId, record.StopId);
        Assert.Empty(free.Holds);
    }

    [Fact]
    public void WhileHeld_TheVehicleReportsHolding_AndBeforeThatDwelling()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 600);
        var sc = Window(0, 3600);
        var opt = new SimulationOptions(Seed: 5);
        var free = new SimulationEngine(net, sc, opt).RunToEnd().StopEvents.Single(e => e.StopIndex == 4);

        var engine = new SimulationEngine(net, sc, opt, new FixedHoldAt(4, 100));
        engine.Step(free.ArrSec + 0.5 - engine.NowSec);
        Assert.Equal("dwelling", Assert.Single(engine.Vehicles).Status);

        engine.Step(free.DepSec + 50 - engine.NowSec); // after boarding would have ended, inside the hold
        var v = Assert.Single(engine.Vehicles);
        Assert.Equal("holding", v.Status);
        Assert.Equal(0, v.SpeedMps);

        engine.Step(free.DepSec + 101 - engine.NowSec);
        Assert.Equal("running", Assert.Single(engine.Vehicles).Status);
    }

    [Fact]
    public void NegativeOrZeroPolicyOutput_IsNoHold()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 600);
        var sc = Window(0, 3600);
        var opt = new SimulationOptions(Seed: 5);

        var free = new SimulationEngine(net, sc, opt).RunToEnd();
        var negative = new SimulationEngine(net, sc, opt, new FixedHoldAt(4, -30)).RunToEnd();

        Assert.Equal(free.StopEvents, negative.StopEvents);
        Assert.Empty(negative.Holds);
    }

    [Fact]
    public void OnlyControlStops_AreHeld()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 600);
        var sc = Window(0, 3600);
        var opt = new SimulationOptions(Seed: 5);

        var all = new SimulationEngine(net, sc, opt, new AlwaysHold(30)).RunToEnd();
        var selected = new SimulationEngine(net, sc, opt, new AlwaysHold(30), new DefaultControlStopSelector(net)).RunToEnd();

        Assert.Equal(11, all.Holds.Count);       // no selector: the first stop and every mid-route stop (not the terminus)
        Assert.Equal(3, selected.Holds.Count);
        Assert.Equal([0, 4, 7], selected.StopEvents.Where(e => e.HoldSec > 0).Select(e => e.StopIndex).OrderBy(i => i));
    }

    private sealed class AlwaysHold(double seconds) : IHoldingPolicy
    {
        public double HoldSeconds(HoldingContext ctx) => seconds;
    }

    // --- The context the policy sees ---------------------------------------------

    /// <summary>Records every context the engine builds.</summary>
    private sealed class Spy : IHoldingPolicy
    {
        public List<HoldingContext> Seen { get; } = [];

        public double HoldSeconds(HoldingContext ctx)
        {
            Seen.Add(ctx);
            return 0;
        }
    }

    [Fact]
    public void TheContext_CarriesTheEnginesOwnForwardBackwardAndScheduledHeadways()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 1200); // two trips, 600 s apart
        var spy = new Spy();
        var result = new SimulationEngine(net, Window(0, 3600), new SimulationOptions(Seed: 3), spy).RunToEnd();

        var lead = SyntheticNetwork.TripIdAt(600);
        var follow = SyntheticNetwork.TripIdAt(1200);

        // The leader has nobody in front of it anywhere.
        Assert.All(spy.Seen.Where(c => c.TripId == lead), c => Assert.Null(c.ForwardHeadwaySec));
        Assert.All(spy.Seen.Where(c => c.TripId == lead), c => Assert.Equal(0, c.ScheduledHeadwaySec));

        // The follower's forward headway at a stop equals its own ready time minus the leader's departure.
        var ctx = spy.Seen.Single(c => c.TripId == follow && c.StopIndex == 6);
        var leadEv = result.StopEvents.Single(e => e.TripId == lead && e.StopIndex == 6);
        var followEv = result.StopEvents.Single(e => e.TripId == follow && e.StopIndex == 6);
        Assert.Equal(followEv.DepSec - leadEv.DepSec, ctx.ForwardHeadwaySec!.Value, 1e-9);
        Assert.Equal(600, ctx.ScheduledHeadwaySec, 1e-9);
        Assert.Equal(followEv.ArrSec, ctx.ArrivalSec, 1e-9);
    }

    [Fact]
    public void TheScheduledHeadway_IsTheGapToThePreviousTripThatServesTheStop()
    {
        // The short trip skips stop 1 and starts at stop 2 between two long ones.
        var net = MetricsCalculatorTests.TwoPatterns(("L1", false, 600), ("S1", true, 1000), ("L2", false, 1800));
        var spy = new Spy();
        new SimulationEngine(net, Window(0, 3600), new SimulationOptions(Seed: 3), spy).RunToEnd();

        double Scheduled(string trip, int stopId) =>
            spy.Seen.Single(c => c.TripId == trip && c.StopId == stopId).ScheduledHeadwaySec;

        Assert.Equal(1200, Scheduled("L2", 1), 1e-9); // behind L1: S1 never calls at stop 1
        Assert.Equal(340, Scheduled("S1", 2), 1e-9);  // 1000 - 660
        Assert.Equal(860, Scheduled("L2", 2), 1e-9);  // 1860 - 1000
    }

    [Fact]
    public void ADoubledDeparture_HasNoScheduledHeadwayToRestore_SoItIsNotHeld()
    {
        var net = MetricsCalculatorTests.TwoPatterns(("A", false, 0), ("B", false, 600), ("B-double", false, 600), ("C", false, 1200));

        foreach (var policy in new IHoldingPolicy[] { new ThresholdHoldingPolicy(), new DaganzoHoldingPolicy() })
        {
            // Without a hold at the first stop, whichever of the pair is behind is left alone at every stop.
            var result = new SimulationEngine(net, Window(0, 3600), new SimulationOptions(Seed: 3), policy).RunToEnd();
            foreach (var stop in result.StopEvents.Where(e => e.TripId.StartsWith('B') && e.StopIndex < 4).GroupBy(e => e.StopId))
                Assert.Equal(0, stop.OrderBy(e => e.ArrSec).ThenBy(e => e.TripId, StringComparer.Ordinal).Last().HoldSec);
        }
    }

    [Fact]
    public void TheBackwardHeadway_IsTheFollowersGapAtThePreviousStop_WhenTheFollowerIsClose()
    {
        // 100 s apart, and the leader loses 300 s at stop 1: the follower is soon right behind it.
        var net = SyntheticNetwork.Line(headwaySec: 100, firstStartSec: 600, lastStartSec: 700);
        var lead = SyntheticNetwork.TripIdAt(600);
        var follow = SyntheticNetwork.TripIdAt(700);
        var spy = new Spy();
        var result = new SimulationEngine(net, Window(0, 3600, new DelayInjection(lead, 1, 300)),
            new SimulationOptions(Seed: 4), spy).RunToEnd();

        var withBackward = spy.Seen.Where(c => c.TripId == lead && c.BackwardHeadwaySec is not null).ToList();
        Assert.NotEmpty(withBackward);
        foreach (var c in withBackward)
        {
            var leadPrev = result.StopEvents.Single(e => e.TripId == lead && e.StopIndex == c.StopIndex - 1);
            var followPrev = result.StopEvents.Single(e => e.TripId == follow && e.StopIndex == c.StopIndex - 1);
            Assert.Equal(followPrev.DepSec - leadPrev.DepSec, c.BackwardHeadwaySec!.Value, 1e-9);
        }

        // Unknown while the follower has not yet passed the previous stop.
        Assert.Null(spy.Seen.Single(c => c.TripId == lead && c.StopIndex == 1).BackwardHeadwaySec);
    }

    [Fact]
    public void ARunWithAnObservingPolicy_IsIdenticalToNoControl()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 3000);
        var sc = Window(0, 4000, new DelayInjection(SyntheticNetwork.TripIdAt(1200), 3, 200));
        var opt = new SimulationOptions(Seed: 9, DemandMultiplier: 1.5);

        var free = new SimulationEngine(net, sc, opt).RunToEnd();
        var observed = new SimulationEngine(net, sc, opt, new Spy(), new DefaultControlStopSelector(net)).RunToEnd();

        Assert.Equal(free.StopEvents, observed.StopEvents);
    }

    // --- Hold at the first stop ----------------------------------------------------

    [Fact]
    public void ATerminalHold_DelaysTheDispatch_WhenTheLeaderLeftLate()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 1200);
        var lead = SyntheticNetwork.TripIdAt(600);
        var follow = SyntheticNetwork.TripIdAt(1200);
        // The leader leaves the first stop 150 s late; the follower would be 450 s behind it, the
        // threshold policy wants 0.8*600 = 480 s, so it holds the follower 30 s.
        var sc = Window(0, 3600, new DelayInjection(lead, 0, 150));

        var result = new SimulationEngine(net, sc, new SimulationOptions(Seed: 1),
            new ThresholdHoldingPolicy(), new DefaultControlStopSelector(net)).RunToEnd();

        var leader0 = result.StopEvents.Single(e => e.TripId == lead && e.StopIndex == 0);
        var follower0 = result.StopEvents.Single(e => e.TripId == follow && e.StopIndex == 0);
        Assert.Equal(750, leader0.DepSec, 1e-9);                 // 600 + the injected 150 s
        Assert.Equal(1200, follower0.ArrSec, 1e-9);              // reached its first stop on time
        Assert.Equal(30, follower0.HoldSec, 1e-9);
        Assert.Equal(1230, follower0.DepSec, 1e-9);
    }

    // --- Paired seeds ----------------------------------------------------------------

    [Fact]
    public void TheSameSeed_GivesTheSameRandomDraws_RegardlessOfPolicy()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 25200, lastStartSec: 32400);
        var sc = Window(25200, 32400,
            new DelayInjection(SyntheticNetwork.TripIdAt(26400), 3, 240),
            new DelayInjection(SyntheticNetwork.TripIdAt(28800), 3, 240));
        var opt = new SimulationOptions(Seed: 11, DemandMultiplier: 1.5);
        var selector = new DefaultControlStopSelector(net);

        var free = new SimulationEngine(net, sc, opt, NoControlPolicy.Instance, selector).RunToEnd(false);
        var thr = new SimulationEngine(net, sc, opt, new ThresholdHoldingPolicy(), selector).RunToEnd(false);
        var dag = new SimulationEngine(net, sc, opt, new DaganzoHoldingPolicy(), selector).RunToEnd(false);

        // Non-vacuous: the policies really do something different from each other.
        Assert.NotEmpty(thr.Holds);
        Assert.NotEmpty(dag.Holds);
        Assert.NotEqual(free.StopEvents.Select(e => e.DepSec), thr.StopEvents.Select(e => e.DepSec));

        // The travel-time draw is keyed by (seed, trip, stop) only: the running time of every
        // segment is identical under every policy, whatever the holds did to the timing.
        foreach (var other in new[] { thr, dag })
        {
            foreach (var trip in free.StopEvents.Select(e => e.TripId).Distinct())
            {
                var a = free.StopEvents.Where(e => e.TripId == trip).OrderBy(e => e.StopIndex).ToList();
                var b = other.StopEvents.Where(e => e.TripId == trip).OrderBy(e => e.StopIndex).ToList();
                Assert.Equal(a.Count, b.Count);
                for (var i = 0; i + 1 < a.Count; i++)
                    Assert.Equal(a[i + 1].ArrSec - a[i].DepSec, b[i + 1].ArrSec - b[i].DepSec, 1e-6);
            }
        }
    }

    [Fact]
    public void RecordingTrajectories_DoesNotChangeTheStopEvents()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 1800);
        var sc = Window(0, 2400, new DelayInjection(SyntheticNetwork.TripIdAt(1200), 2, 150));
        var opt = new SimulationOptions(Seed: 2);
        var policy = new ThresholdHoldingPolicy();
        var selector = new DefaultControlStopSelector(net);

        var withTraj = new SimulationEngine(net, sc, opt, policy, selector).RunToEnd();
        var without = new SimulationEngine(net, sc, opt, policy, selector).RunToEnd(recordTrajectories: false);

        Assert.Equal(withTraj.StopEvents, without.StopEvents);
        Assert.Equal(withTraj.Holds, without.Holds);
        Assert.NotEmpty(withTraj.Trajectories);
        Assert.Empty(without.Trajectories);
    }
}
