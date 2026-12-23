using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Headways;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;

namespace Tursib.Transit.Tests;

/// <summary>The live hold decision and the lifecycle of an advice (stage 4C), both pure.</summary>
public class LiveHoldingAdvisorTests
{
    // Stops every 400 m, shape starting 20 m before the first one: stop i is at 20 + 400·i.
    private static readonly TransitNetwork Net = SyntheticNetwork.Line(firstStartSec: 3600, lastStartSec: 4200);
    private static readonly TripPattern Pattern = Net.CanonicalPattern(SyntheticNetwork.RouteId, 0)!;
    private static readonly IControlStopSelector Selector = new DefaultControlStopSelector(Net);
    private static readonly int ControlIndex = DefaultControlStopSelector.ControlIndexes(Pattern)[1];
    private static double StopDist => Pattern.StopDistM[ControlIndex];
    private static int StopId => Pattern.StopIds[ControlIndex];

    private static readonly IHoldingPolicy Policy = new ThresholdHoldingPolicy(alpha: 0.8, maxHoldSec: 120);

    private static TripMatch Match(double dist, string id = "tail") => new(
        id, "T0110", SyntheticNetwork.RouteId, 0, Pattern.PatternId, dist, 5000, 0, 0, 0, 0, MatchMethod.Declared, 0);

    private static HeadwaySample Headway(double? time, double scheduled = 100) => new(
        SyntheticNetwork.RouteId, 0, "lead", "tail", "T0100", "T0110", 200, time, scheduled,
        time / scheduled, 0);

    private static IReadOnlyList<HoldDecision> Decide(
        double dist, HeadwaySample? sample, IControlStopSelector? selector = null, IHoldingPolicy? policy = null,
        bool decided = false, double leaderHold = 0) =>
        LiveHoldingAdvisor.Decide(Net, [Match(dist)], sample is null ? [] : [sample], policy ?? Policy,
            selector ?? Selector, new LiveHoldingOptions(DecisionDistanceM: 200, AtStopToleranceM: 30, MinHoldSec: 5),
            4000, (_, _, _) => decided, (vehicle, trip, stop) =>
                (vehicle, trip) == ("lead", "T0100") && stop == StopId ? leaderHold : 0);

    [Fact]
    public void ACloseFollowerApproachingAControlStop_IsHeld_ByThePolicyAmount()
    {
        var d = Assert.Single(Decide(StopDist - 150, Headway(time: 30)));

        Assert.Equal(("tail", StopId, ControlIndex), (d.VehicleId, d.StopId, d.StopIndex));
        Assert.Equal(50, d.HoldSec);                 // 0.8 · 100 − 30
        Assert.Equal(30, d.ForwardHeadwaySec);
        Assert.Equal(100, d.ScheduledHeadwaySec);
        Assert.Equal($"Stop {ControlIndex + 1}", d.StopName);
    }

    [Fact]
    public void TheDaganzoPolicy_IsFedTheSameHeadways()
    {
        var d = Assert.Single(Decide(StopDist, Headway(time: 30), policy: new DaganzoHoldingPolicy(60, 0.6, 180)));

        Assert.Equal(102, d.HoldSec);                // 60 + 0.6 · (100 − 30)
    }

    [Theory]
    [InlineData(80)]     // on headway: 0.8·100 − 80 = 0
    [InlineData(77)]     // 3 s, below the minimum worth a command
    public void NoUsefulHold_IsStillADecision_OfZeroSeconds(double headway)
    {
        Assert.Equal(0, Assert.Single(Decide(StopDist, Headway(headway))).HoldSec);
    }

    [Theory]
    [InlineData(-201)]   // not yet in the decision window
    [InlineData(31)]     // already past the stop
    public void OutsideTheDecisionWindow_NothingIsDecided(double offset)
    {
        Assert.Empty(Decide(StopDist + offset, Headway(time: 10)));
    }

    [Fact]
    public void OnlyControlStopsCount_UnlessEveryStopIsAllowed()
    {
        var other = Pattern.StopDistM[ControlIndex + 1];
        Assert.Empty(Decide(other, Headway(time: 10)));
        Assert.Single(LiveHoldingAdvisor.Decide(Net, [Match(other)], [Headway(10)], Policy, controlStops: null,
            new LiveHoldingOptions(), 4000, (_, _, _) => false, (_, _, _) => 0));
    }

    [Theory]
    [InlineData(0, 25)]    // just left the first stop: a hold there could not reach it
    [InlineData(11, 0)]    // the terminus: nothing departs from it
    public void NeitherEndOfTheLineIsHeldAt(int stopIndex, double past)
    {
        var options = new LiveHoldingOptions(DecisionDistanceM: 100);
        Assert.Empty(LiveHoldingAdvisor.Decide(Net, [Match(Pattern.StopDistM[stopIndex] + past)], [Headway(10)], Policy,
            controlStops: null, options, 4000, (_, _, _) => false, (_, _, _) => 0));
    }

    [Fact]
    public void WithoutALeaderOrAnObservedHeadway_OrOnceDecided_NothingHappens()
    {
        Assert.Empty(Decide(StopDist, sample: null));
        Assert.Empty(Decide(StopDist, Headway(time: null)));
        Assert.Empty(Decide(StopDist, Headway(time: 10, scheduled: 0)));
        Assert.Empty(Decide(StopDist, Headway(time: 10), decided: true));
    }

    [Fact]
    public void TheLeadersAdvisedHoldAtTheStop_IsNotCountedAsHeadway()
    {
        // 90 s since the leader got here, 60 of which it was told to wait: it left only 30 s ago.
        var d = Assert.Single(Decide(StopDist, Headway(time: 90), leaderHold: 60));

        Assert.Equal(30, d.ForwardHeadwaySec);
        Assert.Equal(50, d.HoldSec);
    }
}

public class HoldAdviceBookTests
{
    private static HoldDecision Decision(string vehicle = "v1", string trip = "T1", int stop = 5, int hold = 60) =>
        new(vehicle, trip, 1, 0, stop, "Stop", 2, hold, 30, 120);

    private static HoldAdvice Add(HoldAdviceBook book, string id = "a1", long now = 1000, HoldDecision? d = null) =>
        book.Record(d ?? Decision(), "threshold", id, now, ttlSec: 100)!;

    [Fact]
    public void AnAdvice_IsSent_ThenApplied_Once()
    {
        var book = new HoldAdviceBook();
        var advice = Add(book);
        Assert.Equal((AdviceState.Sent, 1100L), (advice.State, advice.ExpiresAt));
        Assert.Equal(60, book.AdvisedHoldSec("v1", "T1", 5));

        var applied = book.Acknowledge("a1", "v1", applied: true, reason: null, now: 1030);

        Assert.Equal((AdviceState.Applied, 1030L), (applied!.State, applied.StateAt));
        Assert.Null(book.Acknowledge("a1", "v1", applied: true, null, 1031));      // redelivery
        Assert.Null(book.Acknowledge("a1", "v1", applied: false, "expired", 1032)); // final
        Assert.Empty(book.ExpireOverdue(5000, graceSec: 0));
    }

    [Fact]
    public void AnswersForAnotherVehicleOrAnUnknownId_AreIgnored_AndOddReasonsAreNotKept()
    {
        var book = new HoldAdviceBook();
        Add(book);

        Assert.Null(book.Acknowledge("a1", "v2", applied: true, null, 1001));
        Assert.Null(book.Acknowledge("nope", "v1", applied: true, null, 1001));

        var rejected = book.Acknowledge("a1", "v1", applied: false, "<script>", 1002);
        Assert.Equal((AdviceState.Expired, HoldRejection.Expired), (rejected!.State, rejected.Reason));
        Assert.Equal(0, book.AdvisedHoldSec("v1", "T1", 5));
        Assert.Null(book.Acknowledge("a1", "v1", applied: true, null, 1003));      // rejected is final
    }

    [Fact]
    public void AnUnansweredAdvice_TimesOut_ButALateAppliedStillCounts()
    {
        var book = new HoldAdviceBook();
        Add(book);

        Assert.Empty(book.ExpireOverdue(1110, graceSec: 10));
        var expired = Assert.Single(book.ExpireOverdue(1111, graceSec: 10));
        Assert.Equal((AdviceState.Expired, HoldAdviceBook.Timeout), (expired.State, expired.Reason));

        var late = book.Acknowledge("a1", "v1", applied: true, null, 1112);
        Assert.Equal(AdviceState.Applied, late!.State);
        Assert.Null(late.Reason);
    }

    [Fact]
    public void ACommandThatCouldNotBeSent_Fails()
    {
        var book = new HoldAdviceBook();
        Add(book);

        Assert.Equal(HoldAdviceBook.PublishFailed, book.Fail("a1", 1001)!.Reason);
        Assert.Null(book.Fail("a1", 1002));
    }

    [Fact]
    public void AVisit_IsDecidedOnce_AlsoWhenTheDecisionWasNoHold()
    {
        var book = new HoldAdviceBook(redecideAfterSec: 600);

        Assert.False(book.IsDecided("v1", "T1", 5, 1000));
        Assert.Null(book.Record(Decision(hold: 0), "threshold", "a0", 1000, 100));

        Assert.True(book.IsDecided("v1", "T1", 5, 1000 + 3000));   // same trip: never again
        Assert.True(book.IsDecided("v1", "T2", 5, 1000 + 599));    // trip corrected while at the stop
        Assert.False(book.IsDecided("v1", "T2", 5, 1000 + 600));   // the next trip
        Assert.False(book.IsDecided("v1", "T1", 6, 1000));
        Assert.Empty(book.List());

        book.ExpireOverdue(1000 + 3 * 3600, 0);
        Assert.False(book.IsDecided("v1", "T1", 5, 1000 + 3 * 3600));
    }

    [Fact]
    public void TheList_IsNewestFirst_FilteredByRoute_AndBounded()
    {
        var book = new HoldAdviceBook(capacity: 2);
        Add(book, "a1", 1000);
        Add(book, "a2", 1001, Decision("v2"));
        Add(book, "a3", 1002, Decision("v3") with { RouteId = 9 });

        Assert.Equal(["a3", "a2"], book.List().Select(a => a.Id));
        Assert.Equal(["a2"], book.List(routeId: 1).Select(a => a.Id));
        Assert.Equal(["a3"], book.List(limit: 1).Select(a => a.Id));
    }
}

public class HoldingPolicyFactoryTests
{
    [Fact]
    public void BuildsTheConfiguredPolicy_WithItsDefaultsOrGivenParameters()
    {
        Assert.Equal("threshold(alpha=0.8,max=120s)", HoldingPolicyFactory.Create("Threshold").Name);
        Assert.Equal("daganzo(slack=60s,alpha=0.6,max=180s)", HoldingPolicyFactory.Create("daganzo").Name);
        Assert.Equal("daganzo(slack=0s,alpha=0.5,max=90s)",
            HoldingPolicyFactory.Create("daganzo", alpha: 0.5, slackSec: 0, maxHoldSec: 90).Name);
    }

    [Fact]
    public void RejectsUnknownNamesAndImpossibleParameters()
    {
        Assert.Throws<ArgumentException>(() => HoldingPolicyFactory.Create("magic"));
        Assert.Throws<ArgumentOutOfRangeException>(() => HoldingPolicyFactory.Create("threshold", alpha: -1));
    }
}
