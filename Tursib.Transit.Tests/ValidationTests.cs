using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;
using Tursib.Transit.Validation;
using static Tursib.Transit.Tests.HeadwayFixture;

namespace Tursib.Transit.Tests;

/// <summary>Replay and measurement of positions on the made-up street of <see cref="HeadwayFixture"/>.</summary>
public class ValidationTests
{
    private static readonly ServiceClock Clock = ServiceClock.Bucharest();
    private static readonly long Midnight = new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.FromHours(2)).ToUnixTimeSeconds();

    private static PositionReport At(string vehicle, double sec, double northM, int? route = 1, double eastM = 0, string? stop = null) =>
        new(Midnight + (long)sec, vehicle, route, Geodesy.FromLocal(Origin, new LocalPoint(eastM, northM)), stop);

    /// <summary>
    /// A bus every 5 s from the first stop to the last at the timetable's speed, starting at
    /// <paramref name="startSec"/> and standing <paramref name="standSec"/> at stop index 2.
    /// </summary>
    private static IEnumerable<PositionReport> Drive(string vehicle, int startSec, int standSec = 0)
    {
        const double standAt = 1000;
        var reached = standAt / SpeedMps;
        for (var t = 0; ; t += 5)
        {
            var driven = t <= reached ? t : Math.Max(reached, t - standSec);
            var north = driven * SpeedMps;
            if (north > 2500) yield break;
            yield return At(vehicle, startSec + t, north);
        }
    }

    private static (ReplayResult Replay, ReplayMetrics Metrics, MatchQuality Quality) Measure(IEnumerable<PositionReport> reports, TransitNetwork? network = null)
    {
        var net = network ?? Street().Build();
        var replay = PositionReplay.Run(reports, net, Clock);
        var metrics = ReplayMetrics.Compute(replay, net, T1 - 600, T3 + 1800);
        return (replay, metrics, MatchQuality.Compute(replay, metrics, net, T1 - 600, T3 + 1800));
    }

    [Fact]
    public void Distribution_InterpolatesQuantiles()
    {
        var d = Distribution.Of([40, 10, 30, 20, 50]);
        Assert.Equal(5, d.Count);
        Assert.Equal(30, d.P50);
        Assert.Equal(20, d.P25);
        Assert.Equal(14, d.P10, 9);
        Assert.Equal(30, d.Mean);
        Assert.Equal(0, Distribution.Of([]).P90);
    }

    [Fact]
    public void KsDistance_IsZeroForTheSameSampleAndOneForDisjointOnes()
    {
        Assert.Equal(0, Distribution.KsDistance([1, 2, 2, 3], [3, 2, 1, 2]));
        Assert.Equal(1, Distribution.KsDistance([1, 2], [5, 6]));
        Assert.Equal(0.5, Distribution.KsDistance([1, 2, 3, 4], [3, 4]));
    }

    [Theory]
    [InlineData("Piața Cibin 2", "Piata  cibin-2")]
    [InlineData("ȘTEFAN CEL MARE", "Stefan cel Mare")]
    public void NormalizeName_IgnoresCaseDiacriticsAndPunctuation(string a, string b) =>
        Assert.Equal(MatchQuality.NormalizeName(a), MatchQuality.NormalizeName(b));

    [Fact]
    public void Replay_ExplainsWhyAPositionIsNotMatched()
    {
        var (replay, _, quality) = Measure(
        [
            At("garage", T1 + 60, 250, route: null),
            At("absent", T1 + 60, 250, route: 9),
            At("night", T1 - 4000, 250),
            At("far", T1 + 60, 250, eastM: 400),
            At("ok", T1 + 60, 250),
        ]);
        var outcomes = replay.Points.ToDictionary(p => p.Report.VehicleId, p => p.Outcome);
        Assert.Equal(MatchOutcome.UnknownLine, outcomes["garage"]);
        Assert.Equal(MatchOutcome.UnknownLine, outcomes["absent"]);
        Assert.Equal(MatchOutcome.OutsideSchedule, outcomes["night"]);
        Assert.Equal(MatchOutcome.OffRoute, outcomes["far"]);
        Assert.Equal(MatchOutcome.Matched, outcomes["ok"]);
        Assert.Equal(400, replay.Points.Single(p => p.Report.VehicleId == "far").OffsetToRouteM!.Value, 0);
        Assert.Equal(3, quality.KnownLineVehicles);
        Assert.Equal(1, quality.MostlyMatchedVehicles);
        Assert.Null(quality.CorrectTripShare);
    }

    [Fact]
    public void Replay_SkipsAPositionThatIsNotNewer()
    {
        var (replay, _, _) = Measure([At("a", T1 + 60, 250), At("a", T1 + 60, 250), At("a", T1 + 65, 270)]);
        Assert.Equal(2, replay.Points.Count);
    }

    [Fact]
    public void Metrics_MeasureDwellDelayAndSpeed()
    {
        var (_, m, q) = Measure(Drive("a", T1, standSec: 30));

        // Only the third stop is served; the run is on time before it and 30 s late after it.
        var dwell = m.Visits.Where(v => v.DwellSec is not null).ToDictionary(v => v.StopIndex, v => v.DwellSec!.Value);
        Assert.Equal([1, 2, 3, 4], dwell.Keys.Order());
        Assert.InRange(dwell[2], 25, 30);
        Assert.Equal(0, dwell[1] + dwell[3] + dwell[4]);

        var clearZone = 40 / SpeedMps; // the visit ends 40 m past the stop
        Assert.Equal(clearZone, m.Visits.Single(v => v.StopIndex == 1).DelaySec, 0);
        Assert.Equal(clearZone + 30, m.Visits.Single(v => v.StopIndex == 4).DelaySec, 0);

        Assert.All(m.BetweenStopsKmh, v => Assert.Equal(SpeedMps * 3.6, v, 0));
        Assert.Equal(0, m.StandingElsewhereShare);
        Assert.True(m.StandingAtStopsShare > 0);
        Assert.Equal(0, q.MidRunTripChanges);
    }

    [Fact]
    public void Metrics_MeasureObservedAgainstScheduledHeadways()
    {
        // Timetable: every 200 s. The third bus runs 150 s late, so the headways are 200 and 350 s.
        var (_, m, _) = Measure(Drive("a", T1).Concat(Drive("b", T2)).Concat(Drive("c", T3 + 150)));
        Assert.Equal(8, m.HeadwaySec.Length); // two gaps at each of the four intermediate stops
        Assert.Equal(200, m.HeadwaySec.Min(), 0);
        Assert.Equal(350, m.HeadwaySec.Max(), 0);
        var route = Assert.Single(m.Routes);
        Assert.Equal(200, route.MedianScheduledSec);
        Assert.Equal(0, route.CloseShare);
    }

    [Fact]
    public void Regularity_WithTooFewHeadways_HasNoCv()
    {
        // Two buses give one headway per stop: a CV of 0 would read as perfectly regular.
        var (_, m, _) = Measure(Drive("a", T1).Concat(Drive("b", T2)));
        var route = Assert.Single(m.Routes);
        Assert.True(double.IsNaN(route.HeadwayCv));
    }

    [Fact]
    public void Episodes_SayWhenTheFollowerIsOnATripNotYetDue()
    {
        // The second bus leaves 10 s after the first, so it holds the next trip, due 200 s later.
        var (_, m, q) = Measure(Drive("a", T1).Concat(Drive("b", T1 + 10)));
        var episode = Assert.Single(m.Episodes);
        Assert.True(episode.MinDistanceM < 150);
        Assert.True(episode.DurationSec > 0);
        Assert.Equal(1, q.EpisodeFollowerNotDueShare);
    }

    [Fact]
    public void DwellFeedback_FindsTheExtraStandingTimePerSecondOfHeadway()
    {
        // At the third stop the three buses stand 10, 30 and 50 s; the measured headway grows with it.
        var reports = Drive("a", T1, 10).Concat(Drive("b", T2, 30)).Concat(Drive("c", T3 + 200, 50));
        var feedback = Measure(reports).Metrics.DwellFeedback;
        Assert.Equal(8, feedback.Count);
        Assert.InRange(feedback.SecPerHeadwaySec, 0.01, 0.12);
        Assert.Equal(0, Measure(Drive("a", T1)).Metrics.DwellFeedback.SecPerHeadwaySec);
    }

    [Fact]
    public void ReportedStopHeadways_NeedNoMatcher()
    {
        // Each bus moves on from stop 102; the gaps between those moments are 100, 100 and 400 s.
        var reports = new[] { 0, 100, 200, 600 }.SelectMany((t, i) => new[]
        {
            At($"v{i}", T1 + t, 0, stop: "Stop 102"),
            At($"v{i}", T1 + t + 5, 0, stop: "Stop 103"),
        });
        var route = Assert.Single(ReportedStopHeadways.CvByRoute(reports, Street().Build()));
        Assert.Equal(1, route.Key);
        Assert.Equal(3, route.Value.Headways);
        Assert.Equal(Math.Sqrt(20000) / 200, route.Value.Cv, 6);
    }

    [Fact]
    public void Runs_SplitOnALongSilence()
    {
        var net = Street().Build();
        var reports = Drive("a", T1).Where(r => r.UnixTime - Midnight - T1 is < 200 or > 300);
        var runs = RunExtractor.Extract(PositionReplay.Run(reports, net, Clock), net, new ReplayOptions());
        Assert.Equal(2, runs.Count);
        Assert.Null(runs[0].Crossing(1000));
        Assert.NotNull(runs[1].Crossing(2000));
    }

    [Fact]
    public void Quality_ComparesTheReportedStopWithTheMatch()
    {
        // Between stop 101 (500 m) and 102 (1000 m), heading north.
        var (_, _, q) = Measure(
        [
            At("a", T1 + 150, 625, stop: "Stop 102"),
            At("a", T1 + 155, 646, stop: "stop 101"),
            At("a", T1 + 160, 667, stop: "Stop 105"),
            At("a", T1 + 165, 688, stop: "Elsewhere"),
        ]);
        Assert.Equal(3, q.StopChecked);
        Assert.Equal(1.0 / 3, q.StopIsNext, 6);
        Assert.Equal(2.0 / 3, q.StopWithinOne, 6);
        Assert.Equal(1, q.StopOnPattern);
    }

    [Fact]
    public void SimulatedFeed_OfAnExactTimetable_ReadsAsOnTime()
    {
        var net = Street().Build();
        var snapshots = Enumerable.Range(0, 200).Select(i => T1 + i * 5).ToList();
        var exact = new SimulationOptions(TravelTimeCv: 0, PaxPerMinPerStop: 0, DwellBaseSec: 0);
        var feed = SimulatedFeed.Generate(net, [1], snapshots, Midnight, exact);
        Assert.Equal(feed.Reports, SimulatedFeed.Generate(net, [1], snapshots, Midnight, exact).Reports);

        var (_, m, q) = Measure(feed.Reports, net);
        Assert.NotEmpty(m.DelaySec);
        Assert.All(m.DelaySec, d => Assert.InRange(d, 5, 15)); // 40 m past the stop at 4.2 m/s
        Assert.All(m.DwellSec, d => Assert.Equal(0, d));
        Assert.True(q.CorrectTripShare > 0.95);
    }
}
