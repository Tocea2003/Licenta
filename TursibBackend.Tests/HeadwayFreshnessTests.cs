using Tursib.Contracts;
using Tursib.Transit.Headways;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;
using TursibBackend.Services.Twin;
using Xunit;

namespace TursibBackend.Tests;

/// <summary>
/// Which vehicles take part in headways: a vehicle that stopped reporting drops out after
/// <see cref="TwinOptions.HeadwayMaxAgeSec"/> (while <see cref="NetworkState"/> still lists it until
/// the prune at StaleAfterSeconds), a stationary one that keeps reporting stays, and two vehicles at
/// the same distance are paired.
/// </summary>
public class HeadwayFreshnessTests
{
    private const long Now = 1_800_000_000;
    private const int MaxAge = 60;
    private static readonly TransitNetwork Net = TwinTestHelper.WednesdayNetwork();

    private static VehicleTwin Twin(string id, string tripId, double canonicalDistM, long reportedAt)
    {
        var trip = Net.Trips[tripId];
        var pattern = Net.PatternOf(trip);
        var match = new TripMatch(id, tripId, trip.RouteId, trip.DirectionId, pattern.PatternId, canonicalDistM,
            Net.ShapeOf(pattern).LengthM, 1, pattern.StopIds[1], 0, 0, MatchMethod.Declared, reportedAt);
        return new VehicleTwin(new VehiclePosition { VehicleId = id, RouteId = 1, Timestamp = reportedAt }, match, []);
    }

    private static string Pairs(IEnumerable<HeadwaySample> samples) =>
        string.Join(",", samples.Select(s => $"{s.LeaderVehicleId}>{s.FollowerVehicleId}"));

    [Fact]
    public void AVehicleThatStoppedReporting_DropsOutOfHeadways_ButAFreshStationaryOneStays()
    {
        var twins = new[]
        {
            Twin("moving", "T0800", 1500, Now),
            Twin("stationary", "T2410", 1200, Now),                 // same spot for minutes, still reporting every tick
            Twin("silent", "T0800", 1400, Now - MaxAge - 1)
        };

        var samples = HeadwayEvaluator.Compute(twins, Net, Now, MaxAge);

        Assert.Equal("moving>stationary", Pairs(samples));
        Assert.Equal(300, Assert.Single(samples).DistanceHeadwayM, 3);
    }

    [Fact]
    public void TheAgeLimitIsInclusive_AndTheSilentVehicleReturnsWhenItReportsAgain()
    {
        var edge = Twin("edge", "T2410", 1200, Now - MaxAge);
        var lead = Twin("lead", "T0800", 1500, Now);
        Assert.Single(HeadwayEvaluator.Compute([lead, edge], Net, Now, MaxAge));

        var silent = Twin("edge", "T2410", 1200, Now - MaxAge - 1);
        Assert.Empty(HeadwayEvaluator.Compute([lead, silent], Net, Now, MaxAge));

        var back = Twin("edge", "T2410", 1200, Now);
        Assert.Single(HeadwayEvaluator.Compute([lead, back], Net, Now, MaxAge));
    }

    [Fact]
    public void BetweenTheHeadwayAgeAndThePrune_AVehicleIsListedByTheStateButNotPaired()
    {
        var state = new NetworkState();
        state.Update(Twin("lead", "T0800", 1500, Now));
        state.Update(Twin("quiet", "T2410", 1200, Now - 90));     // 90 s: older than 60, younger than the 120 s prune

        Assert.Empty(state.Prune(DateTimeOffset.FromUnixTimeSeconds(Now), TimeSpan.FromSeconds(120)));
        Assert.Equal(2, state.Snapshot().Count);                   // /api/twin/vehicles still lists it
        Assert.Empty(HeadwayEvaluator.Compute(state.Snapshot(), Net, Now, MaxAge));

        // Once it has been silent past the prune horizon it is gone from the state too; a vehicle that
        // keeps reporting (stationary, fresh timestamp) survives the prune and keeps its pair.
        state.Update(Twin("lead", "T0800", 1500, Now + 200));
        state.Update(Twin("parked", "T2410", 1200, Now + 200));
        var removed = state.Prune(DateTimeOffset.FromUnixTimeSeconds(Now + 200), TimeSpan.FromSeconds(120));
        Assert.Equal(["quiet"], removed);
        Assert.Equal("lead>parked", Pairs(HeadwayEvaluator.Compute(state.Snapshot(), Net, Now + 200, MaxAge)));
    }

    [Fact]
    public void TwoVehiclesAtTheSameDistance_ArePairedEvenWithAThirdBehind()
    {
        var twins = new[]
        {
            Twin("b", "T0800", 1500, Now), Twin("a", "T2410", 1500, Now), Twin("c", "T0800", 1000, Now)
        };

        var samples = HeadwayEvaluator.Compute(twins, Net, Now, MaxAge);

        Assert.Equal("a>b,b>c", Pairs(samples));
        Assert.Equal(0, samples[0].DistanceHeadwayM);
        Assert.Equal(BunchingSeverity.Bunched, BunchingDetector.Classify(samples[0], new BunchingOptions()));
    }

    [Fact]
    public void ASilentVehicleAtTheSameSpot_LeavesOnlyTheOtherPair_WhichIsTheLiveSymptom()
    {
        // Three vehicles listed at 1500 / 1500 / 1000 m, one of the two at 1500 silent for minutes:
        // only ONE sample remains, between the live one and the vehicle behind.
        var twins = new[]
        {
            Twin("a-silent", "T2410", 1500, Now - 600), Twin("b-live", "T0800", 1500, Now), Twin("c", "T0800", 1000, Now)
        };

        Assert.Equal("b-live>c", Pairs(HeadwayEvaluator.Compute(twins, Net, Now, MaxAge)));
    }
}
