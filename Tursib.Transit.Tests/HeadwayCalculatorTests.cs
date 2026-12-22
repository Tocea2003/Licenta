using Tursib.Transit.Headways;
using static Tursib.Transit.Tests.HeadwayFixture;

namespace Tursib.Transit.Tests;

public class HeadwayCalculatorTests
{
    private const long Now = 1_800_000_000;

    [Fact]
    public void EvenlySpacedVehicles_GiveRatioNearOne()
    {
        var net = Street().Build();
        // Schedule speed, 200 s apart = 2500/3 m apart.
        var v = new[]
        {
            Vehicle(net, "bus1", "T1", 2300),
            Vehicle(net, "bus2", "T2", 2300 - 2500.0 / 3),
            Vehicle(net, "bus3", "T3", 2300 - 5000.0 / 3)
        };
        var trajectories = v.ToDictionary(x => x.VehicleId, x => Steady(x.CanonicalDistM, Now));

        var samples = HeadwayCalculator.Compute(v, id => trajectories.GetValueOrDefault(id), net, Now);

        Assert.Equal(2, samples.Count);
        Assert.All(samples, s =>
        {
            Assert.Equal(2500.0 / 3, s.DistanceHeadwayM, 3);
            Assert.Equal(200, s.ScheduledHeadwaySec, 3);
            Assert.Equal(200, s.TimeHeadwaySec!.Value, 3);
            Assert.Equal(1.0, s.Ratio!.Value, 3);
        });
        Assert.Equal(("bus1", "bus2"), (samples[0].LeaderVehicleId, samples[0].FollowerVehicleId));
        Assert.Equal(("bus2", "bus3"), (samples[1].LeaderVehicleId, samples[1].FollowerVehicleId));
        Assert.Equal(("T1", "T2"), (samples[0].LeaderTripId, samples[0].FollowerTripId));
    }

    [Fact]
    public void ClosePair_GivesASmallRatio()
    {
        var net = Street().Build();
        var v = new[] { Vehicle(net, "lead", "T1", 2000), Vehicle(net, "tail", "T2", 1900) };
        var trajectories = v.ToDictionary(x => x.VehicleId, x => Steady(x.CanonicalDistM, Now));

        var s = Assert.Single(HeadwayCalculator.Compute(v, id => trajectories[id], net, Now));

        Assert.Equal(100, s.DistanceHeadwayM, 3);
        Assert.Equal(24, s.TimeHeadwaySec!.Value, 3);          // 100 m at 4.17 m/s
        Assert.Equal(0.12, s.Ratio!.Value, 3);                 // against a 200 s schedule
    }

    [Fact]
    public void OppositeDirections_AreNotPaired()
    {
        var net = Street().Build();
        var v = new[] { Vehicle(net, "north", "T1", 1200), Vehicle(net, "south", "S1T", 1100) };

        Assert.Empty(HeadwayCalculator.Compute(v, _ => null, net, Now));
    }

    [Fact]
    public void VehiclesAtTheTerminals_AreNotInService()
    {
        var net = Street().Build();
        // Both waiting at the origin (layover) and one already at the end of the line.
        var v = new[]
        {
            Vehicle(net, "wait1", "T1", 20), Vehicle(net, "wait2", "T2", 22),
            Vehicle(net, "done", "T3", 2519)
        };

        Assert.Empty(HeadwayCalculator.Compute(v, _ => null, net, Now));
    }

    [Fact]
    public void TimeHeadway_IsInterpolatedFromTheLeadersTrajectory()
    {
        var net = Street().Build();
        var v = new[] { Vehicle(net, "lead", "T1", 2000), Vehicle(net, "tail", "T2", 1000) };
        // Sparse trajectory: 500 m at now-300, 1500 m at now-100 → 1000 m reached at now-200.
        ITrajectory sparse = new PolylineTrajectory([(Now - 300.0, 500.0), (Now - 100.0, 1500.0), ((double)Now, 2000.0)]);

        var s = Assert.Single(HeadwayCalculator.Compute(v, id => id == "lead" ? sparse : null, net, Now));

        Assert.Equal(200, s.TimeHeadwaySec!.Value, 3);
        Assert.Equal(1.0, s.Ratio!.Value, 3);
    }

    [Fact]
    public void UnknownLeaderTrajectory_LeavesTimeHeadwayAndRatioNull()
    {
        var net = Street().Build();
        var v = new[] { Vehicle(net, "lead", "T1", 2000), Vehicle(net, "tail", "T2", 1000) };

        var s = Assert.Single(HeadwayCalculator.Compute(v, _ => null, net, Now));

        Assert.Null(s.TimeHeadwaySec);
        Assert.Null(s.Ratio);
        Assert.Equal(1000, s.DistanceHeadwayM, 3);
        Assert.Equal(200, s.ScheduledHeadwaySec, 3);
    }

    [Fact]
    public void TrajectoryThatDoesNotReachTheFollowersPosition_IsUnknown()
    {
        var net = Street().Build();
        var v = new[] { Vehicle(net, "lead", "T1", 2000), Vehicle(net, "tail", "T2", 100) };
        // History only covers 1000..2000 m: the leader's pass at 100 m is older than the kept window.
        ITrajectory shortHistory = new PolylineTrajectory([(Now - 240.0, 1000.0), ((double)Now, 2000.0)]);

        var s = Assert.Single(HeadwayCalculator.Compute(v, id => id == "lead" ? shortHistory : null, net, Now));

        Assert.Null(s.TimeHeadwaySec);
    }

    [Fact]
    public void ShortTurnPattern_IsMappedOntoTheCanonicalAxis()
    {
        // Canonical: T1, T2 full pattern on S1. "ST" starts at stop 102 (1000 m) on a shorter shape S3.
        var feed = Street();
        feed.Shape("S3", 980, 2520).Trip("ST", 1, "S3", T3, [102, 103, 104, 105]);
        var net = feed.Build();

        var stPattern = net.PatternOf(net.Trips["ST"]);
        var canonical = net.CanonicalPattern(1, 0)!;
        Assert.NotEqual(canonical.PatternId, stPattern.PatternId);

        var map = PatternMap.Build(stPattern, canonical)!;
        // Own distance at its first stop (20 m on S3) is stop 102 at ~1020 m on S1.
        Assert.Equal(canonical.StopDistM[2], map.ToCanonical(stPattern.StopDistM[0]), 1);
        Assert.Equal(stPattern.StopDistM[0], map.ToOwn(canonical.StopDistM[2]), 1);
        // Half-way between two shared stops maps half-way.
        var mid = (stPattern.StopDistM[1] + stPattern.StopDistM[2]) / 2;
        Assert.Equal((canonical.StopDistM[3] + canonical.StopDistM[4]) / 2, map.ToCanonical(mid), 1);

        // A short-turn vehicle trailing a full-trip vehicle is compared on the canonical axis.
        var st = CanonicalMapper.Progress(Match(net, "short", "ST", 520), net)!;
        Assert.Equal(1520, st.CanonicalDistM, 1);
        var full = Vehicle(net, "full", "T1", 2000);
        var s = Assert.Single(HeadwayCalculator.Compute([full, st], _ => null, net, Now));
        Assert.Equal(("full", "short"), (s.LeaderVehicleId, s.FollowerVehicleId));
        Assert.Equal(480, s.DistanceHeadwayM, 1);
    }

    [Fact]
    public void PatternsWithoutSharedStops_CannotBeMapped()
    {
        var feed = Street();
        feed.Stop(200, 600).Stop(201, 900).Shape("S4", 580, 920).Trip("ODD", 1, "S4", T3, [200, 201]);
        var net = feed.Build();

        var odd = Match(net, "odd", "ODD", 100);
        Assert.Null(CanonicalMapper.Progress(odd, net));
    }

    [Fact]
    public void CoLocatedVehicles_FormAPairAndTheVehicleBehindPairsWithTheLastOfThem()
    {
        var net = Street().Build();
        // Same canonical distance, ids chosen so the tie-break (ordinal id) is observable.
        var v = new[]
        {
            Vehicle(net, "bus-b", "T1", 1300),
            Vehicle(net, "bus-a", "T2", 1300),
            Vehicle(net, "bus-c", "T3", 900)
        };

        var samples = HeadwayCalculator.Compute(v, _ => null, net, Now);

        Assert.Equal(2, samples.Count);
        Assert.Equal(("bus-a", "bus-b", 0.0), (samples[0].LeaderVehicleId, samples[0].FollowerVehicleId, samples[0].DistanceHeadwayM));
        Assert.Equal(("bus-b", "bus-c", 400.0), (samples[1].LeaderVehicleId, samples[1].FollowerVehicleId, samples[1].DistanceHeadwayM));
        Assert.Equal(BunchingSeverity.Bunched, BunchingDetector.Classify(samples[0], new BunchingOptions()));
    }

    [Fact]
    public void TheTieOrderDoesNotDependOnTheInputOrder()
    {
        var net = Street().Build();
        var a = Vehicle(net, "bus-a", "T1", 1300);
        var b = Vehicle(net, "bus-b", "T2", 1300);
        var c = Vehicle(net, "bus-c", "T3", 900);

        foreach (var order in new[] { new[] { a, b, c }, new[] { c, b, a }, new[] { b, c, a }, new[] { b, a, c } })
        {
            var samples = HeadwayCalculator.Compute(order, _ => null, net, Now);
            Assert.Equal(["bus-a>bus-b", "bus-b>bus-c"], samples.Select(s => $"{s.LeaderVehicleId}>{s.FollowerVehicleId}"));
        }
    }

    [Fact]
    public void ThreeVehiclesOnOneSpot_GiveTwoZeroDistancePairs()
    {
        var net = Street().Build();
        var v = new[]
        {
            Vehicle(net, "z", "T1", 1300), Vehicle(net, "x", "T2", 1300), Vehicle(net, "y", "T3", 1300)
        };

        var samples = HeadwayCalculator.Compute(v, _ => null, net, Now);

        Assert.Equal(["x>y", "y>z"], samples.Select(s => $"{s.LeaderVehicleId}>{s.FollowerVehicleId}"));
        Assert.All(samples, s =>
        {
            Assert.Equal(0, s.DistanceHeadwayM);
            Assert.Equal(BunchingSeverity.Bunched, BunchingDetector.Classify(s, new BunchingOptions()));
        });
    }

    [Fact]
    public void ACoLocatedPairIsOneEpisode_EvenWhenTheTieOrderFlips()
    {
        var net = Street().Build();
        var detector = new BunchingDetector(new BunchingOptions());
        var a = Vehicle(net, "bus-a", "T1", 1300);
        var b = Vehicle(net, "bus-b", "T2", 1300);
        var bAhead = Vehicle(net, "bus-b", "T2", 1310);   // the follower overtakes by 10 m

        detector.Evaluate(HeadwayCalculator.Compute([a, b], _ => null, net, Now), Now);
        var opened = Assert.Single(detector.Evaluate(HeadwayCalculator.Compute([a, b], _ => null, net, Now + 10), Now + 10));

        // bus-b now leads: the sample's leader/follower swap, but it is still the same unordered pair.
        var swapped = HeadwayCalculator.Compute([a, bAhead], _ => null, net, Now + 20);
        Assert.Equal(("bus-b", "bus-a", 10.0), (swapped[0].LeaderVehicleId, swapped[0].FollowerVehicleId, swapped[0].DistanceHeadwayM));
        Assert.Empty(detector.Evaluate(swapped, Now + 20));
        Assert.Equal(1, detector.OpenCount);
        Assert.Null(opened.EndedAt);
    }

    [Fact]
    public void AFollowerThatOvertakes_SwapsLeaderAndFollower()
    {
        var net = Street().Build();
        var before = HeadwayCalculator.Compute([Vehicle(net, "lead", "T1", 1500), Vehicle(net, "tail", "T2", 1200)], _ => null, net, Now);
        var after = HeadwayCalculator.Compute([Vehicle(net, "lead", "T1", 1500), Vehicle(net, "tail", "T2", 1600)], _ => null, net, Now);

        Assert.Equal(("lead", "tail", 300.0), (before[0].LeaderVehicleId, before[0].FollowerVehicleId, before[0].DistanceHeadwayM));
        Assert.Equal(("tail", "lead", 100.0), (after[0].LeaderVehicleId, after[0].FollowerVehicleId, after[0].DistanceHeadwayM));
    }
}
