using Tursib.Transit.Experiments;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Tests;

public class MetricsCalculatorTests
{
    private const int Stops = 7; // indexes 0..6; 1..5 are interior

    /// <summary>One trip's events: departure time at every stop index (arrival = departure).</summary>
    private static IEnumerable<StopEvent> Trip(string id, double[] dep, double[]? hold = null, double? arrivalOffset = null)
    {
        for (var i = 0; i < dep.Length; i++)
            yield return new StopEvent($"bus_{id}", id, 1, 0, i, 100 + i,
                dep[i] - (i > 0 ? arrivalOffset ?? 0 : 0), dep[i], 0, hold?[i] ?? 0);
    }

    private static double[] Same(double value) => Enumerable.Repeat(value, Stops).ToArray();

    [Fact]
    public void CvAndWait_AreExactOnHandBuiltHeadways()
    {
        // Stop 1: headways 300, 600 -> mean 450, population sd 150 -> CV 1/3;
        //         wait = (300^2 + 600^2) / 2 / (2 * 450) = 250.
        // Stop 2: headways 300, 300 -> CV 0, wait 150.
        // Every other interior stop is a copy of stop 2 (so CV 0 / wait 150), except stops 3-5 which we
        // make regular too. Average over the 5 interior stops is then computed below.
        double[] a = [0, 100, 200, 300, 400, 500, 600];
        double[] b = [0, 400, 500, 600, 700, 800, 900];
        double[] c = [0, 1000, 800, 900, 1000, 1100, 1200];
        var events = Trip("A", a).Concat(Trip("B", b)).Concat(Trip("C", c)).ToList();

        var m = MetricsCalculator.Compute("p", 7, events, ScheduleReference.Constant(600));

        // Stop 1: 100, 400, 1000 -> headways 300, 600.   Stop 2: 200, 500, 800 -> 300, 300.
        // Stops 3..5: 300/600/900?  A=300,400,500; B=600,700,800; C=900,1000,1100 -> 300, 300 each.
        var expectedCv = (1.0 / 3.0 + 0 + 0 + 0 + 0) / 5.0;
        var expectedWait = (250.0 + 150 + 150 + 150 + 150) / 5.0;
        Assert.Equal(expectedCv, m.HeadwayCv, 1e-12);
        Assert.Equal(expectedWait, m.MeanWaitSec, 1e-12);

        // Scheduled headway 600 everywhere -> scheduled wait 300 at every stop.
        Assert.Equal(expectedWait - 300, m.ExcessWaitSec, 1e-12);
        Assert.Equal(0, m.BunchingEpisodes);
        Assert.Equal("p", m.Policy);
        Assert.Equal(7, m.Seed);
    }

    [Fact]
    public void RegularService_HasZeroCvAndWaitOfHalfTheHeadway()
    {
        var events = Enumerable.Range(0, 4)
            .SelectMany(k => Trip($"T{k}", Enumerable.Range(0, Stops).Select(i => k * 600.0 + i * 60).ToArray()))
            .ToList();

        var m = MetricsCalculator.Compute("regular", 1, events, ScheduleReference.Constant(600));

        Assert.Equal(0, m.HeadwayCv, 1e-12);
        Assert.Equal(300, m.MeanWaitSec, 1e-9);
        Assert.Equal(0, m.ExcessWaitSec, 1e-9);
        Assert.Equal(0, m.BunchingEpisodes);
    }

    [Fact]
    public void FirstAndLastStops_AreExcludedFromHeadwayStatistics()
    {
        // Wildly irregular at the first stop and the terminus, perfectly regular in between.
        double[] a = [0, 100, 200, 300, 400, 500, 600];
        double[] b = [50, 700, 800, 900, 1000, 1100, 1250];
        double[] c = [5000, 1300, 1400, 1500, 1600, 1700, 7777];
        var events = Trip("A", a).Concat(Trip("B", b)).Concat(Trip("C", c)).ToList();

        var m = MetricsCalculator.Compute("x", 1, events, ScheduleReference.Constant(600));

        Assert.Equal(0, m.HeadwayCv, 1e-12);
        Assert.Equal(300, m.MeanWaitSec, 1e-9); // headways 600, 600
    }

    [Fact]
    public void BunchingEpisodes_CountRunsOfConsecutiveStopsOfTheSamePairAsOne()
    {
        // Leader departs every stop at 0,100,...; the follower trails by 100 s (below 0.25 * 600 = 150)
        // at stops 1-3, by 400 s at stop 4, and by 100 s again at stop 5: two episodes for the pair.
        double[] lead = [0, 100, 200, 300, 400, 500, 600];
        double[] follow = [600, 200, 300, 400, 800, 600, 700];
        var events = Trip("L", lead).Concat(Trip("F", follow)).ToList();

        var m = MetricsCalculator.Compute("b", 1, events, ScheduleReference.Constant(600));

        Assert.Equal(2, m.BunchingEpisodes);
    }

    [Fact]
    public void BunchingEpisodes_AreCountedPerPair_AndAHeadwayAtTheThresholdIsNotBunched()
    {
        // Three trips: B is 100 s behind A at stops 1-2 (bunched), C is exactly 150 s behind B (= 0.25 * 600, not bunched).
        double[] a = [0, 100, 200, 300, 400, 500, 600];
        double[] b = [600, 200, 300, 600, 700, 800, 900];
        double[] c = [1200, 350, 450, 750, 850, 950, 1050];
        var events = Trip("A", a).Concat(Trip("B", b)).Concat(Trip("C", c)).ToList();

        var m = MetricsCalculator.Compute("b", 1, events, ScheduleReference.Constant(600));

        // Stop 1: A100, B200, C350 -> A-B 100 bunched, B-C 150 not. Stop 2: A200, B300, C450 -> same.
        // Stop 3: A300, B600, C750 -> A-B 300, B-C 150.
        Assert.Equal(1, m.BunchingEpisodes);
    }

    [Fact]
    public void ScheduleReference_ReadsTheTimetableAndTheNominalHeadway()
    {
        var net = SyntheticNetwork.Line(firstStartSec: 0, lastStartSec: 1200);
        var sc = new SimulationScenario([1], 0, 0, 1200, []);
        var reference = ScheduleReference.From(net, sc);

        var t0 = SyntheticNetwork.TripIdAt(0);
        var t1 = SyntheticNetwork.TripIdAt(600);
        Assert.Equal(600, reference.HeadwaySec(1, 0));
        Assert.Equal(70.0, reference.ScheduledDepSec(t0, 1)!.Value);
        Assert.Equal(670.0, reference.ScheduledDepSec(t1, 1)!.Value);
        Assert.Null(reference.ScheduledDepSec("nope", 1));
    }

    [Fact]
    public void MeanHold_IsPerTrip_AndTripTimeRunsFromTheFirstToTheLastArrival()
    {
        double[] hold1 = [0, 0, 40, 0, 20, 0, 0];
        double[] hold2 = [0, 0, 0, 0, 0, 0, 0];
        double[] dep = [0, 100, 200, 300, 400, 500, 600];
        double[] dep2 = [1000, 1100, 1200, 1300, 1400, 1500, 1700];
        var events = Trip("A", dep, hold1).Concat(Trip("B", dep2, hold2)).ToList();

        var m = MetricsCalculator.Compute("h", 1, events, ScheduleReference.Constant(600));

        Assert.Equal((60.0 + 0) / 2, m.MeanHoldSec, 1e-12);
        // A: 600 - 0; B: 1700 - 1000 -> mean 650.
        Assert.Equal(650, m.MeanTripTimeSec, 1e-12);
    }

    [Fact]
    public void ExpectedWait_IsHalfTheMeanSquareOverTheMean()
    {
        Assert.Equal(300, MetricsCalculator.ExpectedWait([600, 600]), 1e-12);
        Assert.Equal(250, MetricsCalculator.ExpectedWait([300, 600]), 1e-12);
        Assert.Equal(0, MetricsCalculator.ExpectedWait([]));
    }
}
