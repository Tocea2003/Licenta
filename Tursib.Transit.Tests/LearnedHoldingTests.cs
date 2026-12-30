using Tursib.Transit.Control;
using Tursib.Transit.Control.Learning;
using Tursib.Transit.Experiments;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Tests;

public class LearnedHoldingTests
{
    private static readonly TransitNetwork Net = SyntheticNetwork.Line();
    private static readonly SimulationScenario Window = new([SyntheticNetwork.RouteId], 0, 7 * 3600, 10 * 3600, []);
    private static readonly SimulationOptions Sim = SimulationOptions.Calibrated;
    private static readonly HoldingTrainingOptions Training = new(TripTimeWeight: 0.05, Iterations: 10, Episodes: 30);

    /// <summary>One properly trained model for the tests of what was learned; the others train briefly.</summary>
    private static readonly Lazy<LearnedHoldingModel> Trained = new(() => Train());

    private static LearnedHoldingModel Train(HoldingTrainingOptions? options = null) => HoldingTrainer.Train(Net, [Window], Sim, options ?? Training);

    private static HoldingContext Context(double? forward, double? follower = null, double scheduled = 600, double progress = 0.33) =>
        new("v", "t", 1, 0, 4, 104, 0, forward ?? 0, forward, null, scheduled, 0, progress, follower, 600);

    [Fact]
    public void Training_IsDeterministic()
    {
        var small = Training with { Iterations = 2, Episodes = 2 };
        Assert.Equal(Train(small).ToJson(), Train(small).ToJson());
    }

    [Fact]
    public void TheLearnedPolicy_LowersTheObjective_OnUnseenSeeds()
    {
        var result = ExperimentRunner.Run(Net, Window, Sim with { Seed = 5_000 },
            [NoControlPolicy.Instance, new LearnedHoldingPolicy(Trained.Value)], seeds: 60);
        var gain = result[1].PairedVsFirst!;
        Assert.True(gain.MeanWaitSec.High < 0, $"wait {gain.MeanWaitSec}");
        Assert.True(gain.MeanWaitSec.Mean + 0.05 * gain.MeanTripTimeSec.Mean < 0, $"{gain.MeanWaitSec} {gain.MeanTripTimeSec}");
    }

    [Fact]
    public void ItHoldsABusThatFollowsClosely_AndNotOneThatIsFarBehind()
    {
        var policy = new LearnedHoldingPolicy(Trained.Value);
        Assert.True(policy.HoldSeconds(Context(forward: 120, follower: 900)) > 0);
        Assert.Equal(0, policy.HoldSeconds(Context(forward: 1100, follower: 300)));
    }

    [Fact]
    public void TheClassicalRules_AreSpecialCases()
    {
        LearnedHoldingPolicy With(params double[] g) => new(new LearnedHoldingModel(0, true, 180, [g, g, g]));
        foreach (var forward in new double[] { 0, 200, 450, 580, 900 })
        {
            Assert.Equal(new ThresholdHoldingPolicy(0.8, 180).HoldSeconds(Context(forward)), With(-0.2, 1, 0, 0).HoldSeconds(Context(forward)), 6);
            Assert.Equal(new DaganzoHoldingPolicy(0, 0.6, 180).HoldSeconds(Context(forward)), With(0, 0.6, 0, 0).HoldSeconds(Context(forward)), 6);
        }
    }

    [Fact]
    public void NothingIsHeld_WithoutABusAheadOrAScheduledHeadway()
    {
        var policy = new LearnedHoldingPolicy(Train(Training with { Iterations = 2, Episodes = 2 }));
        Assert.Equal(0, policy.HoldSeconds(Context(forward: null)));
        Assert.Equal(0, policy.HoldSeconds(Context(forward: 100, scheduled: 0)));
    }

    [Fact]
    public void WithoutTheFollower_ItsGapDoesNotMatter()
    {
        var policy = new LearnedHoldingPolicy(Train(Training with { Iterations = 2, Episodes = 2, UseFollower = false }));
        foreach (var forward in new[] { 60, 300, 600 })
            Assert.Equal(policy.HoldSeconds(Context(forward, follower: 60)), policy.HoldSeconds(Context(forward, follower: 1500)));
    }

    [Fact]
    public void AModel_SurvivesJson_AndABrokenOneIsRejected()
    {
        var model = Train(Training with { Iterations = 2, Episodes = 2 });
        Assert.Equal(model.ToJson(), LearnedHoldingModel.FromJson(model.ToJson()).ToJson());
        Assert.Throws<InvalidDataException>(() => LearnedHoldingModel.FromJson((model with { Gains = [[1]] }).ToJson()));
    }

    /// <summary>The engine tells a policy where the next bus is, from departures that already happened.</summary>
    [Fact]
    public void TheEngine_ReportsTheFollower_OnlyOnceItIsOnTheRoad()
    {
        var seen = new List<HoldingContext>();
        new SimulationEngine(Net, Window with { HorizonSec = 14 * 3600 }, new SimulationOptions(TravelTimeCv: 0, PaxPerMinPerStop: 0, DwellBaseSec: 0),
            new Recorder(seen)).RunToEnd(recordTrajectories: false);
        // Trips run 11 x 70 = 770 s at a 600 s headway: the next bus leaves when this one is past stop 8.
        var trip = seen.Where(c => c.TripId == SyntheticNetwork.TripIdAt(8 * 3600)).ToList();
        Assert.All(trip.Where(c => c.StopIndex <= 8), c => Assert.Null(c.FollowerGapSec));
        Assert.All(trip.Where(c => c.StopIndex >= 9), c => Assert.Equal(600, c.FollowerGapSec!.Value, 3));
        Assert.All(trip, c => Assert.Equal(600, c.ScheduledFollowerGapSec));
        Assert.Equal(0, trip[0].Progress);
        Assert.Equal(0, seen.Last(c => c.StopIndex == 0).ScheduledFollowerGapSec);
    }

    private sealed class Recorder(List<HoldingContext> seen) : IHoldingPolicy
    {
        public double HoldSeconds(HoldingContext ctx) { seen.Add(ctx); return 0; }
    }
}
