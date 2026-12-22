using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Simulation;
using Xunit.Abstractions;

namespace Tursib.Transit.Tests;

public class ExperimentRunnerTests(ITestOutputHelper output)
{
    private static readonly SimulationOptions Options = new(Seed: 1, DemandMultiplier: 1.5);

    /// <summary>07:00-10:00, a 240 s delay on four trips: the stage-4B scenario.</summary>
    private static SimulationScenario Scenario() => new(
        [SyntheticNetwork.RouteId], 0, 7 * 3600, 10 * 3600,
        Enumerable.Range(0, 4)
            .Select(i => (Perturbation)new DelayInjection(SyntheticNetwork.TripIdAt(7 * 3600 + 600 * (2 + 4 * i)), 3, 240))
            .ToList());

    private static IReadOnlyList<IHoldingPolicy> Policies() =>
        [NoControlPolicy.Instance, new ThresholdHoldingPolicy(), new DaganzoHoldingPolicy()];

    // --- Statistics ------------------------------------------------------------

    [Fact]
    public void MeanCi_UsesStudentTForSmallSamples()
    {
        var ci = MeanCi.FromSamples([1, 2, 3, 4, 5]);
        Assert.Equal(3, ci.Mean, 1e-12);
        // sd = sqrt(2.5), se = sd / sqrt(5), t(0.975, 4) = 2.776
        Assert.Equal(2.776 * Math.Sqrt(2.5) / Math.Sqrt(5), ci.HalfWidth95, 1e-9);
        Assert.Equal(ci.Mean - ci.HalfWidth95, ci.Low, 1e-12);
    }

    [Fact]
    public void MeanCi_UsesTheNormalQuantileFromThirtySamples()
    {
        var values = Enumerable.Range(0, 30).Select(i => (double)i).ToList();
        var ci = MeanCi.FromSamples(values);
        var sd = Math.Sqrt(values.Sum(v => (v - 14.5) * (v - 14.5)) / 29);
        Assert.Equal(1.96 * sd / Math.Sqrt(30), ci.HalfWidth95, 1e-9);
    }

    [Fact]
    public void MeanCi_HasNoIntervalForOneSampleAndNoMeanForNone()
    {
        Assert.Equal(5, MeanCi.FromSamples([5]).Mean);
        Assert.True(double.IsNaN(MeanCi.FromSamples([5]).HalfWidth95));
        Assert.True(double.IsNaN(MeanCi.FromSamples([]).Mean));
        Assert.Equal(0, MeanCi.FromSamples([2, 2, 2]).HalfWidth95, 1e-12);
    }

    // --- Runner ------------------------------------------------------------------

    [Fact]
    public void Run_IsDeterministic()
    {
        var net = SyntheticNetwork.Line();
        var a = ExperimentRunner.Run(net, Scenario(), Options, Policies(), seeds: 4);
        var b = ExperimentRunner.Run(net, Scenario(), Options, Policies(), seeds: 4);

        Assert.Equal(a.Count, b.Count);
        for (var i = 0; i < a.Count; i++)
            Assert.Equal(a[i].PerSeed, b[i].PerSeed);
        Assert.Equal(ExperimentReport.ToCsv(a), ExperimentReport.ToCsv(b));
    }

    [Fact]
    public void Run_UsesConsecutiveSeedsFromTheBaseSeed_AndEveryPolicyGetsEverySeed()
    {
        var net = SyntheticNetwork.Line();
        var summaries = ExperimentRunner.Run(net, Scenario(), Options with { Seed = 100 }, Policies(), seeds: 5);

        Assert.Equal(3, summaries.Count);
        foreach (var s in summaries)
        {
            Assert.Equal(5, s.Seeds);
            Assert.Equal([100, 101, 102, 103, 104], s.PerSeed.Select(m => m.Seed));
            Assert.All(s.PerSeed, m => Assert.Equal(s.Policy, m.Policy));
        }
        Assert.Null(summaries[0].PairedVsFirst);
        Assert.NotNull(summaries[1].PairedVsFirst);
    }

    [Fact]
    public void Run_PairsSeeds_SoTheSamePolicyTwiceHasZeroDifference()
    {
        // Two no-control "policies" share every random draw, so the paired difference is exactly 0
        // with a zero-width interval — what common random numbers buy us.
        var net = SyntheticNetwork.Line();
        var summaries = ExperimentRunner.Run(net, Scenario(), Options,
            [NoControlPolicy.Instance, new NoControlPolicy()], seeds: 6);

        var diff = summaries[1].PairedVsFirst!;
        Assert.Equal(0, diff.HeadwayCv.Mean, 1e-12);
        Assert.Equal(0, diff.HeadwayCv.HalfWidth95, 1e-12);
        Assert.Equal(0, diff.MeanTripTimeSec.Mean, 1e-12);
        Assert.Equal(0, diff.BunchingEpisodes.Mean, 1e-12);
    }

    [Fact]
    public void Run_RejectsEmptyPolicyListsAndNonPositiveSeedCounts()
    {
        var net = SyntheticNetwork.Line();
        Assert.Throws<ArgumentException>(() => ExperimentRunner.Run(net, Scenario(), Options, [], 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExperimentRunner.Run(net, Scenario(), Options, Policies(), 0));
    }

    [Fact]
    public void Report_RendersMarkdownTablesAndOneCsvRowPerRun()
    {
        var net = SyntheticNetwork.Line();
        var summaries = ExperimentRunner.Run(net, Scenario(), Options, Policies(), seeds: 3);

        var markdown = ExperimentReport.ToMarkdown(summaries);
        Assert.Contains("| no-control |", markdown);
        Assert.Contains("threshold(alpha=0.8,max=120s)", markdown);
        Assert.Contains("±", markdown);
        Assert.Contains("Diferențe pereche", markdown);

        var csv = ExperimentReport.ToCsv(summaries).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1 + 3 * 3, csv.Length);
        Assert.StartsWith("policy,seed,", csv[0]);
        Assert.Contains("no-control", csv[1]);
    }

    [Fact]
    public void IneffectivePerturbations_NamesTheOnesTheEngineWouldSkip()
    {
        var net = SyntheticNetwork.Line();
        var inWindow = SyntheticNetwork.TripIdAt(8 * 3600);
        SimulationScenario With(params Perturbation[] p) => Scenario() with { Perturbations = p };

        Assert.Empty(ExperimentRunner.IneffectivePerturbations(net, Scenario()));
        Assert.Empty(ExperimentRunner.IneffectivePerturbations(net,
            With(new DelayInjection(inWindow, 0, 60), new CancelTrip(inWindow), new ExtraTrip(inWindow, 300))));

        Assert.Equal(5, ExperimentRunner.IneffectivePerturbations(net, With(
            new DelayInjection("nope", 3, 60),
            new DelayInjection(SyntheticNetwork.TripIdAt(6 * 3600), 3, 60), // before the window
            new DelayInjection(inWindow, 11, 60),                          // the terminus
            new CancelTrip("nope"),
            new ExtraTrip(inWindow, 4 * 3600))).Count);                    // shifted out of the window
    }

    [Fact]
    public void Report_StatesTheTimetableTheRunIsMeasuredAgainst()
    {
        var summaries = ExperimentRunner.Run(SyntheticNetwork.Line(), Scenario(), Options, Policies(), seeds: 3);
        var text = ExperimentReport.TimetableToMarkdown(summaries);

        Assert.Contains("CV headway 0.000, așteptare medie 300.0 s, timp mediu de cursă 770.0 s", text);
        Assert.Contains("| no-control |", text);
        Assert.All(summaries, s => Assert.All(s.PerSeed, m => Assert.Equal(m.MeanWaitSec - 300, m.ExcessWaitSec, 1e-9)));
    }

    // --- The effect ----------------------------------------------------------------

    [Fact]
    public void Holding_ReducesHeadwayVariationAndBunching_AtTheCostOfTripTime()
    {
        // A synthetic 12-stop line with a 10-minute headway; four trips lose 4 minutes at stop 3
        // and the headway-dependent dwell turns each into a bunched pair (1.5x peak demand).
        var net = SyntheticNetwork.Line(stops: 12, headwaySec: 600);
        var summaries = ExperimentRunner.Run(net, Scenario(), Options, Policies(), seeds: 12);
        output.WriteLine(ExperimentReport.ToMarkdown(summaries));

        var free = summaries[0];
        Assert.True(free.BunchingEpisodes.Mean > 1, $"expected bunching without control, got {free.BunchingEpisodes.Mean}");
        Assert.Equal(0, free.MeanHoldSec.Mean);

        foreach (var controlled in summaries.Skip(1))
        {
            Assert.True(controlled.HeadwayCv.Mean < free.HeadwayCv.Mean,
                $"{controlled.Policy}: CV {controlled.HeadwayCv.Mean:F3} vs {free.HeadwayCv.Mean:F3}");
            Assert.True(controlled.BunchingEpisodes.Mean < free.BunchingEpisodes.Mean,
                $"{controlled.Policy}: episodes {controlled.BunchingEpisodes.Mean:F2} vs {free.BunchingEpisodes.Mean:F2}");
            Assert.True(controlled.MeanTripTimeSec.Mean >= free.MeanTripTimeSec.Mean,
                $"{controlled.Policy}: trip time {controlled.MeanTripTimeSec.Mean:F0} vs {free.MeanTripTimeSec.Mean:F0}");
            Assert.True(controlled.MeanHoldSec.Mean > 0);

            // The paired difference is significant: its interval excludes zero on the effect
            // (a lower CV) and on the cost (a longer trip).
            var paired = controlled.PairedVsFirst!;
            Assert.True(paired.HeadwayCv.High < 0, $"{controlled.Policy}: ΔCV {paired.HeadwayCv}");
            Assert.True(paired.MeanTripTimeSec.Low > 0, $"{controlled.Policy}: Δtrip {paired.MeanTripTimeSec}");
        }

        // The threshold policy is the cheap one, Daganzo (with slack) trades more time for a steadier headway.
        Assert.True(summaries[1].MeanTripTimeSec.Mean < summaries[2].MeanTripTimeSec.Mean);
        Assert.True(summaries[2].HeadwayCv.Mean < summaries[1].HeadwayCv.Mean);
    }

    [Fact]
    public void WithoutAnyDelay_ControlStillNeverIncreasesTheHeadwayCv()
    {
        var net = SyntheticNetwork.Line();
        var sc = new SimulationScenario([SyntheticNetwork.RouteId], 0, 7 * 3600, 10 * 3600, []);
        var summaries = ExperimentRunner.Run(net, sc, Options, Policies(), seeds: 10);

        foreach (var s in summaries.Skip(1))
            Assert.True(s.HeadwayCv.Mean <= summaries[0].HeadwayCv.Mean + 1e-9, $"{s.Policy}: {s.HeadwayCv.Mean} vs {summaries[0].HeadwayCv.Mean}");
    }

    [Fact]
    public void SyntheticLine_HasTheRequestedShape()
    {
        var net = SyntheticNetwork.Line(stops: 12, headwaySec: 600, firstStartSec: 6 * 3600, lastStartSec: 11 * 3600);

        Assert.Equal(31, net.Trips.Count);
        var pattern = net.CanonicalPattern(SyntheticNetwork.RouteId, 0)!;
        Assert.Equal(12, pattern.StopCount);
        Assert.Equal(400, pattern.StopDistM[1] - pattern.StopDistM[0], 1.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => SyntheticNetwork.Line(stops: 2));
    }
}
