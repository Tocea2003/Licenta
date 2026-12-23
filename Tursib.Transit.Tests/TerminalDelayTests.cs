using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Simulation;
using Tursib.Transit.Validation;

namespace Tursib.Transit.Tests;

/// <summary>Buses that leave the first stop late by a random amount, as measured on recorded positions.</summary>
public class TerminalDelayTests
{
    private static readonly SimulationScenario Window =
        new([SyntheticNetwork.RouteId], 0, 0, 7200, [], HorizonSec: 7200 + 3 * 3600);

    private static SimulationResult Run(SimulationOptions options, IHoldingPolicy? policy = null)
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 6600);
        return new SimulationEngine(net, Window, options, policy,
            policy is null ? null : new DefaultControlStopSelector(net)).RunToEnd();
    }

    private static Dictionary<string, double> Departures(SimulationResult result) =>
        result.StopEvents.Where(e => e.StopIndex == 0).ToDictionary(e => e.TripId, e => e.DepSec);

    private static readonly SimulationOptions Late = new(Seed: 3, TerminalDelayMedianSec: 40, TerminalDelaySigma: 1.5);

    [Fact]
    public void IsOffByDefault_SoEveryBusLeavesOnTheSecond()
    {
        var departures = Departures(Run(new SimulationOptions(Seed: 3)));

        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 6600);
        Assert.All(departures, d => Assert.Equal(net.Trips[d.Key].DepSec[0], d.Value, 1e-9));
    }

    [Fact]
    public void DelaysDepartures_NeverEarly_NeverBeyondTheCap()
    {
        var onTime = Departures(Run(new SimulationOptions(Seed: 3)));
        var late = Departures(Run(Late with { TerminalDelayMaxSec = 200 }));

        var delays = late.Select(d => d.Value - onTime[d.Key]).ToList();
        Assert.All(delays, d => Assert.InRange(d, 0, 200));
        Assert.Contains(delays, d => d > 40);
        Assert.True(delays.Distinct().Count() > 3, "delays should differ between trips");
    }

    [Fact]
    public void IsTheSameForEveryPolicy_SoRunsStayPaired()
    {
        var free = Departures(Run(Late));
        // A policy that never holds sees the same late departures; one that holds can only add to them.
        var held = Departures(Run(Late, new ThresholdHoldingPolicy()));

        Assert.All(free, d => Assert.True(held[d.Key] >= d.Value - 1e-9));
        Assert.Equal(Run(Late).StopEvents, Run(Late).StopEvents);
    }

    [Fact]
    public void PassengersWhoArriveWhileTheBusIsLate_BoardIt()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 600); // one bus
        var options = new SimulationOptions(Seed: 3, PaxPerMinPerStop: 12);
        int Boarded(SimulationOptions o) =>
            new SimulationEngine(net, Window, o).RunToEnd().StopEvents.Single(e => e.StopIndex == 0).Boardings;

        var onTime = Boarded(options);
        var late = Boarded(options with { TerminalDelayMedianSec = 600, TerminalDelaySigma = 0.01 });

        // Ten more minutes of arrivals on top of the usual ten.
        Assert.InRange(late / (double)onTime, 1.7, 2.3);
    }

    [Fact]
    public void NobodyIsCountedTwice_WhenTheBusAheadLeftLate()
    {
        var options = new SimulationOptions(Seed: 3, PaxPerMinPerStop: 12);
        int Total(SimulationOptions o) => Run(o).StopEvents.Where(e => e.StopIndex == 0).Sum(e => e.Boardings);

        var onTime = Total(options);
        var uniformlyLate = Total(options with { TerminalDelayMedianSec = 600, TerminalDelaySigma = 0.01 });

        // Every bus ten minutes late keeps the same ten-minute spacing; only the first one collects more.
        Assert.InRange(uniformlyLate - onTime, 0, 200);
    }

    [Fact]
    public void ABusStillWaitingAtTheTerminalWhenTheReplayEnds_IsLeftOut()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 1800);
        var options = new SimulationOptions(Seed: 3, TerminalDelayMedianSec: 600, TerminalDelaySigma: 0.01);

        // The last trip is due at 1800 and leaves about ten minutes later, after the last answer.
        var feed = SimulatedFeed.Generate(net, [SyntheticNetwork.RouteId], [1500, 1900], 0, options);

        Assert.NotEmpty(feed.Reports);
        Assert.DoesNotContain(feed.Reports, r => r.TrueTripId == SyntheticNetwork.TripIdAt(1800));
    }

    [Fact]
    public void WithoutTerminalHolding_NoPolicyHoldsAtTheFirstStop()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 6600);
        var result = new SimulationEngine(net, Window, Late with { TerminalDelaySigma = 1.84 },
            new ThresholdHoldingPolicy(), new DefaultControlStopSelector(net, holdAtFirstStop: false)).RunToEnd();

        Assert.NotEmpty(result.Holds);
        Assert.All(result.StopEvents.Where(e => e.StopIndex == 0), e => Assert.Equal(0, e.HoldSec));
    }
}
