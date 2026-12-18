using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Network;

namespace Tursib.Transit.Tests;

public class HoldingPolicyTests
{
    private static HoldingContext Ctx(double? forward, double scheduled = 600) =>
        new("route_1_bus_0", "T1", 1, 0, 4, 104, 1000, 500, forward, null, scheduled, 0);

    // --- Threshold -------------------------------------------------------------

    [Theory]
    [InlineData(400, 80)]    // 0.8*600 - 400
    [InlineData(300, 120)]   // 180 clamped to the 120 s cap
    [InlineData(480, 0)]     // exactly at the target gap: no hold
    [InlineData(600, 0)]     // on schedule: negative raw value clamps to 0
    [InlineData(1500, 0)]    // far behind: never negative
    public void Threshold_HoldsUntilTheTargetGapAndClamps(double forward, double expected)
    {
        var policy = new ThresholdHoldingPolicy(alpha: 0.8, maxHoldSec: 120);
        Assert.Equal(expected, policy.HoldSeconds(Ctx(forward)), 1e-9);
    }

    [Fact]
    public void Threshold_DefaultsAreTheDocumentedOnes()
    {
        var policy = new ThresholdHoldingPolicy();
        Assert.Equal(0.8, policy.Alpha);
        Assert.Equal(120, policy.MaxHoldSec);
    }

    [Fact]
    public void Threshold_DoesNotHoldWithoutAForwardOrScheduledHeadway()
    {
        var policy = new ThresholdHoldingPolicy();
        Assert.Equal(0, policy.HoldSeconds(Ctx(null)));
        Assert.Equal(0, policy.HoldSeconds(Ctx(100, scheduled: 0)));
    }

    // --- Daganzo ---------------------------------------------------------------

    [Theory]
    [InlineData(600, 60)]    // on schedule: only the slack
    [InlineData(400, 180)]   // 60 + 0.6*200 = 180, exactly the cap
    [InlineData(300, 180)]   // 60 + 0.6*300 = 240, clamped to 180
    [InlineData(500, 120)]   // 60 + 0.6*100
    [InlineData(650, 30)]    // slightly ahead of the target: slack is eaten (60 - 0.6*50)
    public void Daganzo_AddsSlackToTheHeadwayError(double forward, double expected)
    {
        var policy = new DaganzoHoldingPolicy(slackSec: 60, alpha: 0.6, maxHoldSec: 180);
        Assert.Equal(expected, policy.HoldSeconds(Ctx(forward)), 1e-9);
    }

    [Fact]
    public void Daganzo_NoHoldOnceTheForwardHeadwayPassesTheThreshold()
    {
        var policy = new DaganzoHoldingPolicy(slackSec: 60, alpha: 0.6, maxHoldSec: 180);
        // slack + alpha*(H - f) = 0  <=>  f = H + slack/alpha = 700
        Assert.Equal(0, policy.HoldSeconds(Ctx(700)), 1e-9);
        Assert.Equal(0, policy.HoldSeconds(Ctx(700.1)));
        Assert.Equal(0, policy.HoldSeconds(Ctx(1200)));
        Assert.True(policy.HoldSeconds(Ctx(699)) > 0);
    }

    [Fact]
    public void Daganzo_DoesNotHoldWithoutAForwardOrScheduledHeadway()
    {
        var policy = new DaganzoHoldingPolicy();
        Assert.Equal(0, policy.HoldSeconds(Ctx(null)));
        Assert.Equal(0, policy.HoldSeconds(Ctx(100, scheduled: 0)));
    }

    [Fact]
    public void Policies_RejectNegativeParameters()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ThresholdHoldingPolicy(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ThresholdHoldingPolicy(0.8, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DaganzoHoldingPolicy(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DaganzoHoldingPolicy(60, -0.5));
    }

    [Fact]
    public void Names_CarryThePolicyAndItsParameters()
    {
        Assert.Equal("no-control", NoControlPolicy.Instance.Name);
        Assert.Equal("threshold(alpha=0.8,max=120s)", new ThresholdHoldingPolicy().Name);
        Assert.Equal("daganzo(slack=60s,alpha=0.6,max=180s)", new DaganzoHoldingPolicy().Name);
    }

    // --- Control stops ----------------------------------------------------------

    [Fact]
    public void DefaultControlStops_AreTheFirstStopAndTheOnesNearestAThirdAndTwoThirds()
    {
        var net = SyntheticNetwork.Line(stops: 12, firstStartSec: 600, lastStartSec: 600);
        var pattern = net.CanonicalPattern(SyntheticNetwork.RouteId, 0)!;

        // 11 intervals of 400 m: 1/3 = 1467 m (stop 4 at 1600 m), 2/3 = 2933 m (stop 7 at 2800 m).
        Assert.Equal([0, 4, 7], DefaultControlStopSelector.ControlIndexes(pattern));

        var selector = new DefaultControlStopSelector(net);
        var controlIds = Enumerable.Range(0, 12)
            .Where(i => selector.IsControlStop(SyntheticNetwork.RouteId, 0, i, pattern.StopIds[i]))
            .ToArray();
        Assert.Equal([0, 4, 7], controlIds);
        Assert.False(selector.IsControlStop(99, 0, 0, pattern.StopIds[0]));
    }

    [Fact]
    public void DefaultControlStops_NeverIncludeTheTerminusAndHandleShortPatterns()
    {
        var three = SyntheticNetwork.Line(stops: 3, firstStartSec: 600, lastStartSec: 600)
            .CanonicalPattern(SyntheticNetwork.RouteId, 0)!;
        Assert.Equal([0, 1], DefaultControlStopSelector.ControlIndexes(three));

        var twenty = SyntheticNetwork.Line(stops: 20, firstStartSec: 600, lastStartSec: 600)
            .CanonicalPattern(SyntheticNetwork.RouteId, 0)!;
        var indexes = DefaultControlStopSelector.ControlIndexes(twenty);
        Assert.Equal(0, indexes[0]);
        Assert.DoesNotContain(19, indexes);
        Assert.Equal(3, indexes.Count);
    }
}
