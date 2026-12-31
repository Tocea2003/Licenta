using Tursib.Transit.Headways;

namespace Tursib.Transit.Tests;

public class BunchingDetectorTests
{
    private static readonly BunchingOptions Opt = new();

    private static HeadwaySample Sample(double ratio, double distM = 1000, string leader = "a", string follower = "b", int route = 1, long t = 0) =>
        new(route, 0, leader, follower, "T1", "T2", distM, ratio * 300, 300, ratio, t);

    [Fact]
    public void Classify_UsesRatioAndAbsoluteDistance()
    {
        Assert.Equal(BunchingSeverity.None, BunchingDetector.Classify(Sample(0.9), Opt));
        Assert.Equal(BunchingSeverity.Warning, BunchingDetector.Classify(Sample(0.4), Opt));
        Assert.Equal(BunchingSeverity.Bunched, BunchingDetector.Classify(Sample(0.2), Opt));
        // Far too close whatever the ratio says
        Assert.Equal(BunchingSeverity.Bunched, BunchingDetector.Classify(Sample(0.9, distM: 100), Opt));
        // Ratio unknown and far apart: nothing to say
        Assert.Equal(BunchingSeverity.None, BunchingDetector.Classify(Sample(0.1) with { Ratio = null }, Opt));
    }

    [Fact]
    public void ADoubledDeparture_IsNotBunching_ButASwappedPairIs()
    {
        var together = Sample(0.9, distM: 20) with { Ratio = null, ScheduledHeadwaySec = 0 };
        Assert.Equal(BunchingSeverity.None, BunchingDetector.Classify(together, Opt));
        // A negative gap means the later trip has overtaken the earlier one
        Assert.Equal(BunchingSeverity.Bunched, BunchingDetector.Classify(together with { ScheduledHeadwaySec = -300 }, Opt));
    }

    [Fact]
    public void ASingleDip_OpensNothing()
    {
        var d = new BunchingDetector(Opt);

        Assert.Empty(d.Evaluate([Sample(0.9)], 0));
        Assert.Empty(d.Evaluate([Sample(0.3)], 10));
        Assert.Empty(d.Evaluate([Sample(0.9)], 20));
        Assert.Empty(d.Evaluate([Sample(0.3)], 30)); // the streak restarted
        Assert.Equal(0, d.OpenCount);
    }

    [Fact]
    public void OpensAfterTwoEvaluations_AndClosesAfterTwoRecoveries()
    {
        var d = new BunchingDetector(Opt);

        Assert.Empty(d.Evaluate([Sample(0.4)], 100));
        var opened = Assert.Single(d.Evaluate([Sample(0.2, distM: 300)], 110));
        Assert.Null(opened.EndedAt);
        Assert.Equal(100, opened.StartedAt);                  // the first bad evaluation
        Assert.Equal(BunchingSeverity.Bunched, opened.MaxSeverity);
        Assert.Equal(0.2, opened.MinRatio, 6);
        Assert.Equal(300, opened.MinDistanceM, 6);

        // 0.55 is above the warning line but not above the close line: still open, no change reported.
        Assert.Empty(d.Evaluate([Sample(0.55)], 120));
        Assert.Empty(d.Evaluate([Sample(0.8)], 130));          // 1st recovery
        var closed = Assert.Single(d.Evaluate([Sample(0.9)], 140)); // 2nd recovery

        Assert.Equal(opened.Id, closed.Id);
        Assert.Equal(140, closed.EndedAt);
        Assert.Equal(100, closed.StartedAt);
        Assert.Equal(0, d.OpenCount);
    }

    [Fact]
    public void ARelapse_ResetsTheRecoveryStreak()
    {
        var d = new BunchingDetector(Opt);
        d.Evaluate([Sample(0.2)], 0);
        d.Evaluate([Sample(0.2)], 10);

        Assert.Empty(d.Evaluate([Sample(0.9)], 20));
        Assert.Empty(d.Evaluate([Sample(0.2)], 30));   // back down: streak resets
        Assert.Empty(d.Evaluate([Sample(0.9)], 40));
        Assert.Single(d.Evaluate([Sample(0.9)], 50));  // two in a row
    }

    [Fact]
    public void OnePair_IsOneEpisode_EvenWhenTheOrderSwaps()
    {
        var d = new BunchingDetector(Opt);
        var all = new List<BunchingEpisode>();

        all.AddRange(d.Evaluate([Sample(0.2, leader: "a", follower: "b")], 0));
        all.AddRange(d.Evaluate([Sample(0.2, leader: "a", follower: "b")], 10));
        all.AddRange(d.Evaluate([Sample(0.2, leader: "b", follower: "a")], 20)); // overtaken
        all.AddRange(d.Evaluate([Sample(0.2, leader: "b", follower: "a")], 30));

        var opened = Assert.Single(all);
        Assert.Equal(("a", "b"), (opened.LeaderVehicleId, opened.FollowerVehicleId));
        Assert.Equal(1, d.OpenCount);
    }

    [Fact]
    public void DifferentPairs_AndRoutes_AreIndependent()
    {
        var d = new BunchingDetector(Opt);
        IReadOnlyList<HeadwaySample> bad = [Sample(0.2, leader: "a", follower: "b"), Sample(0.2, leader: "c", follower: "d", route: 2)];
        d.Evaluate(bad, 0);

        var opened = d.Evaluate(bad, 10);

        Assert.Equal(2, opened.Count);
        Assert.Equal([1, 2], opened.Select(e => e.RouteId).Order());
    }

    [Fact]
    public void AVanishedPair_CountsAsRecovered()
    {
        var d = new BunchingDetector(Opt);
        d.Evaluate([Sample(0.2)], 0);
        d.Evaluate([Sample(0.2)], 10);

        Assert.Empty(d.Evaluate([], 20));
        var closed = Assert.Single(d.Evaluate([], 30));

        Assert.Equal(30, closed.EndedAt);
        Assert.Equal(0, d.OpenCount);
    }

    [Fact]
    public void DistanceAlone_CanOpenAnEpisode_WithoutARatio()
    {
        var d = new BunchingDetector(Opt);
        var close = Sample(0.9, distM: 80) with { TimeHeadwaySec = null, Ratio = null };

        d.Evaluate([close], 0);
        var opened = Assert.Single(d.Evaluate([close], 10));

        Assert.Equal(1.0, opened.MinRatio);              // no ratio observed
        Assert.Equal(80, opened.MinDistanceM, 6);
        Assert.Equal(BunchingSeverity.Bunched, opened.MaxSeverity);
    }

    [Fact]
    public void CloseAll_ClosesEveryOpenEpisode_AndForgetsThem()
    {
        var d = new BunchingDetector(Opt);
        d.Evaluate([Sample(0.2), Sample(0.2, leader: "c", follower: "d")], 100);
        d.Evaluate([Sample(0.2), Sample(0.2, leader: "c", follower: "d")], 110);
        // A pair that is only pending (one bad evaluation) has no episode to close.
        d.Evaluate([Sample(0.2), Sample(0.2, leader: "c", follower: "d"), Sample(0.2, leader: "e", follower: "f")], 120);
        Assert.Equal(2, d.OpenCount);

        var closed = d.CloseAll(200);

        Assert.Equal(2, closed.Count);
        Assert.All(closed, e => Assert.Equal(200, e.EndedAt));
        Assert.All(closed, e => Assert.Equal(100, e.StartedAt));
        Assert.Equal(0, d.OpenCount);
        Assert.Empty(d.CloseAll(300));
    }
}
