using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Tests;

/// <summary>The vehicle side of the live control loop (stage 4C): holds asked for from outside.</summary>
public class HoldCommandExecutorTests
{
    private const long Unix = 1_800_000_000;
    private const int Stop4 = SyntheticNetwork.FirstStopId + 4;

    private sealed class FixedHoldAt(int stopIndex, double holdSec) : IHoldingPolicy
    {
        public double HoldSeconds(HoldingContext ctx) => ctx.StopIndex == stopIndex ? holdSec : 0;
    }

    private static readonly SimulationScenario Scenario =
        new([SyntheticNetwork.RouteId], 0, 0, 3600, [], HorizonSec: 4 * 3600);

    private static SimulationEngine NewEngine(IHoldingPolicy? policy = null) => new(
        SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 600), Scenario, new SimulationOptions(Seed: 5), policy);

    /// <summary>The stop events of a run without any hold.</summary>
    private static IReadOnlyList<StopEvent> Free() => NewEngine().RunToEnd().StopEvents;

    private static HoldRequest Request(string id = "c1", int stopId = Stop4, int hold = 100,
        string? trip = null, long expires = Unix + 3600) =>
        new(id, "route_1_bus_0", trip, stopId, hold, expires);

    private static SimulationEngine At(double sec, IHoldingPolicy? policy = null)
    {
        var engine = NewEngine(policy);
        engine.Step(sec - engine.NowSec);
        return engine;
    }

    [Fact]
    public void ACommandForAStopAhead_IsAppliedOnArrival_LikeThePolicyHoldOfTheOfflineEngine()
    {
        var engine = At(601);
        var executor = new HoldCommandExecutor(engine);

        Assert.Empty(executor.Accept(Request(), Unix));
        Assert.Equal(1, executor.PendingCount);
        var outcome = Assert.Single(executor.Step(3600, Unix + 1));
        Assert.True(outcome.Applied);
        Assert.Null(outcome.Reason);
        Assert.Equal(0, executor.PendingCount);

        // The same hold decided inside the engine gives exactly the same run.
        var expected = NewEngine(new FixedHoldAt(4, 100)).RunToEnd(recordTrajectories: false);
        var actual = engine.RunToEnd(recordTrajectories: false);
        Assert.Equal(expected.StopEvents, actual.StopEvents);
        Assert.Equal(100, actual.StopEvents.Single(e => e.StopIndex == 4).HoldSec);
        Assert.Equal(100, Assert.Single(actual.Holds).HoldSec);
    }

    [Fact]
    public void ACommandForTheStopTheVehicleIsAt_PushesItsDepartureBack_AtOnce()
    {
        var at4 = Free().Single(e => e.StopIndex == 4);
        var engine = At(at4.ArrSec + 0.5);
        var executor = new HoldCommandExecutor(engine);

        var outcome = Assert.Single(executor.Accept(Request(), Unix));
        Assert.True(outcome.Applied);

        executor.Step(at4.DepSec + 50 - engine.NowSec, Unix + 60);
        Assert.Equal("holding", Assert.Single(engine.Vehicles).Status);
        var held = engine.RunToEnd(recordTrajectories: false).StopEvents.Single(e => e.StopIndex == 4);
        Assert.Equal(at4.DepSec + 100, held.DepSec, 1e-9);
    }

    [Fact]
    public void WithoutCommands_TheExecutorRunsTheEngineExactlyAsAlone()
    {
        var engine = At(601);
        var executor = new HoldCommandExecutor(engine);
        for (var i = 0; i < 100; i++) Assert.Empty(executor.Step(7.3, Unix + i));

        var alone = NewEngine().RunToEnd(recordTrajectories: false);
        Assert.Equal(alone.StopEvents, engine.RunToEnd(recordTrajectories: false).StopEvents);
    }

    [Fact]
    public void ACommandForAStopAlreadyLeft_IsRejected()
    {
        var at4 = Free().Single(e => e.StopIndex == 4);
        var executor = new HoldCommandExecutor(At(at4.DepSec + 1));

        var outcome = Assert.Single(executor.Accept(Request(), Unix));
        Assert.False(outcome.Applied);
        Assert.Equal(HoldRejection.StopPassed, outcome.Reason);
    }

    [Theory]
    [InlineData(Stop4, 0, "T9999", Unix + 60, HoldRejection.InvalidHold)]
    [InlineData(Stop4, HoldCommandExecutor.MaxHoldSec + 1, null, Unix + 60, HoldRejection.InvalidHold)]
    [InlineData(Stop4, 60, "T9999", Unix + 60, HoldRejection.TripMismatch)]
    [InlineData(Stop4, 60, null, Unix - 1, HoldRejection.Expired)]
    [InlineData(999, 60, null, Unix + 60, HoldRejection.StopPassed)]
    [InlineData(SyntheticNetwork.FirstStopId + 11, 60, null, Unix + 60, HoldRejection.StopPassed)] // the terminus
    public void UnusableCommands_AreRejectedWithTheirReason(int stopId, int hold, string? trip, long expires, string reason)
    {
        var executor = new HoldCommandExecutor(At(601));

        var outcome = Assert.Single(executor.Accept(Request(stopId: stopId, hold: hold, trip: trip, expires: expires), Unix));

        Assert.False(outcome.Applied);
        Assert.Equal(reason, outcome.Reason);
    }

    [Fact]
    public void AnUnknownVehicle_IsRejected_AndAnUncheckedTripIdIsAccepted()
    {
        var executor = new HoldCommandExecutor(At(601), requireTripMatch: false);

        var unknown = Assert.Single(executor.Accept(Request() with { VehicleId = "route_1_bus_9" }, Unix));
        Assert.Equal(HoldRejection.UnknownVehicle, unknown.Reason);

        Assert.Empty(executor.Accept(Request("c2", trip: "T9999"), Unix));
        Assert.Equal(1, executor.PendingCount);
    }

    [Fact]
    public void ARedeliveredCommand_IsIgnored_AndANewerOneReplacesTheWaitingOne()
    {
        var engine = At(601);
        var executor = new HoldCommandExecutor(engine);
        executor.Accept(Request("c1", hold: 100), Unix);

        Assert.Empty(executor.Accept(Request("c1", hold: 100), Unix));
        var replaced = Assert.Single(executor.Accept(Request("c2", hold: 40), Unix));
        Assert.Equal(("c1", HoldRejection.Superseded), (replaced.Request.CommandId, replaced.Reason));

        Assert.Equal("c2", Assert.Single(executor.Step(3600, Unix + 1)).Request.CommandId);
        Assert.Equal(40, engine.RunToEnd(recordTrajectories: false).StopEvents.Single(e => e.StopIndex == 4).HoldSec);
    }

    [Fact]
    public void ACommandThatExpiresOnTheWay_IsNeverApplied()
    {
        var engine = At(601);
        var executor = new HoldCommandExecutor(engine);
        executor.Accept(Request(expires: Unix + 10), Unix);

        var outcome = Assert.Single(executor.Step(3600, Unix + 11));

        Assert.Equal(HoldRejection.Expired, outcome.Reason);
        Assert.Equal(Free(), engine.RunToEnd(recordTrajectories: false).StopEvents);
    }
}
