using Tursib.Transit.Headways;
using Tursib.Transit.Network;

namespace Tursib.Transit.Validation;

/// <summary>A run leaving the zone of one stop (all times in service-day seconds).</summary>
/// <param name="LeftSec">When the vehicle left the zone (stop distance + half zone).</param>
/// <param name="DelaySec">LeftSec minus the scheduled departure of the trip matched there.</param>
/// <param name="DwellSec">Time standing inside the zone; 0 when it passed without a measurable stop. Null at the first stop (layover).</param>
public sealed record StopVisit(int RouteId, int DirectionId, int StopId, int StopIndex, string VehicleId, string TripId,
    double LeftSec, double DelaySec, double? DwellSec);

/// <summary>
/// How much longer a bus stands at a stop per extra second since the previous bus left it: the
/// feedback that produces bunching. Least squares within each stop, so busy and quiet stops do not mix.
/// </summary>
public sealed record DwellFeedback(double SecPerHeadwaySec, double StandardError, int Count);

/// <summary>Regularity of one route: averages over the stops of both directions.</summary>
/// <param name="HeadwayCv">Mean over stops of the CV of the observed headways; NaN when no stop has 3 headways in both.</param>
/// <param name="ScheduledCv">The same for the timetable, over the same stops and time window.</param>
/// <param name="MedianHeadwaySec">Median observed headway.</param>
/// <param name="MedianScheduledSec">Median scheduled headway.</param>
/// <param name="CloseShare">Share of observed headways below a quarter of the stop's median scheduled headway.</param>
public sealed record RouteRegularity(int RouteId, int Headways, double HeadwayCv, double ScheduledCv,
    double MedianHeadwaySec, double MedianScheduledSec, double CloseShare);

/// <summary>
/// What the matched positions of one replay say about the traffic. Every value is computed in the
/// same way from recorded and from simulated positions. Contains no vehicle id outside
/// <see cref="Visits"/>.
/// </summary>
public sealed record ReplayMetrics
{
    public required IReadOnlyList<StopVisit> Visits { get; init; }

    /// <summary>Speed between consecutive positions while moving, km/h.</summary>
    public required double[] MovingKmh { get; init; }

    /// <summary>Speed from leaving one stop zone to entering the next, km/h (includes traffic lights).</summary>
    public required double[] BetweenStopsKmh { get; init; }

    /// <summary>For each stretch between two stops driven at least 4 times: CV of its driving time.</summary>
    public required double[] SegmentTimeCv { get; init; }

    /// <summary>Standing time in the zone of each intermediate stop, seconds; 0 = passed.</summary>
    public required double[] DwellSec { get; init; }

    public required DwellFeedback DwellFeedback { get; init; }

    /// <summary>Delay when leaving each intermediate stop, seconds.</summary>
    public required double[] DelaySec { get; init; }

    /// <summary>Delay when leaving the first stop, seconds.</summary>
    public required double[] StartDelaySec { get; init; }

    /// <summary>Observed over scheduled time, per stretch of one trip of at least 10 scheduled minutes.</summary>
    public required double[] TimeRatio { get; init; }

    /// <summary>Observed headways at intermediate stops, seconds.</summary>
    public required double[] HeadwaySec { get; init; }

    /// <summary>Observed headway over the stop's median scheduled headway.</summary>
    public required double[] HeadwayRatio { get; init; }

    /// <summary>Share of the time between the first and the last stop spent standing outside stop zones.</summary>
    public required double StandingElsewhereShare { get; init; }

    /// <summary>Share of the time between the first and the last stop spent standing in stop zones.</summary>
    public required double StandingAtStopsShare { get; init; }

    public required IReadOnlyList<RouteRegularity> Routes { get; init; }

    /// <summary>Bunching episodes of the detector: route, worst severity, how long it was open, closest distance.</summary>
    public required IReadOnlyList<(int RouteId, BunchingSeverity Severity, long DurationSec, double MinDistanceM)> Episodes { get; init; }

    private const double MinSegmentM = 100;       // shorter stretches between zones are dominated by the sampling step
    private const int MinSegmentPasses = 4;
    private const int MinRatioScheduledSec = 600;
    internal const double SameVisitSec = 600;      // the same vehicle at the same stop again: the matcher re-picked, not a new pass

    /// <param name="fromSec">Start of the observation window (service-day seconds); only passes inside it count.</param>
    /// <param name="toSec">End of the window.</param>
    public static ReplayMetrics Compute(ReplayResult replay, TransitNetwork net, int fromSec, int toSec, ReplayOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(replay);
        ArgumentNullException.ThrowIfNull(net);
        var opt = options ?? new ReplayOptions();
        var zone = opt.StopZoneM;

        var visits = new List<StopVisit>();
        var moving = new List<double>();
        var between = new List<double>();
        var ratios = new List<double>();
        var segments = new Dictionary<(string PatternId, int From), List<double>>();
        double served = 0, standingAtStops = 0, standing = 0;

        foreach (var run in RunExtractor.Extract(replay, net, opt))
        {
            var stops = run.Pattern.StopDistM;
            for (var i = 0; i + 1 < run.Points.Count; i++)
            {
                var (a, b) = (run.Points[i], run.Points[i + 1]);
                var dt = b.ServiceSec - a.ServiceSec;
                if (dt <= 0) continue;
                var mps = (b.DistM - a.DistM) / dt;
                if (mps >= opt.MovingMps) moving.Add(mps * 3.6);

                var mid = (a.DistM + b.DistM) / 2;
                if (mid <= stops[0] + zone || mid >= stops[^1] - zone) continue;
                served += dt;
                if (Math.Abs(mps) >= opt.StationaryMps) continue;
                standing += dt;
                if (stops.Any(s => Math.Abs(s - mid) <= zone)) standingAtStops += dt;
            }

            var ofRun = new List<StopVisit>();
            for (var i = 0; i + 1 < stops.Length; i++)
            {
                if (run.Crossing(stops[i] + zone) is not var (left, tripId)) continue;

                if (run.Crossing(stops[i + 1] - zone) is var (reached, _)
                    && stops[i + 1] - stops[i] - 2 * zone is var length && length >= MinSegmentM && reached > left)
                {
                    between.Add(length / (reached - left) * 3.6);
                    var key = (run.Pattern.PatternId, i);
                    if (!segments.TryGetValue(key, out var times)) segments[key] = times = [];
                    times.Add(reached - left);
                }

                var trip = net.Trips[tripId];
                if (trip.PatternId != run.Pattern.PatternId || left < fromSec || left > toSec) continue;
                double? dwell = i > 0 && run.Crossing(stops[i] - zone) is not null
                    ? run.StationarySec(stops[i] - zone, stops[i] + zone, opt.StationaryMps)
                    : null;
                ofRun.Add(new StopVisit(run.Pattern.RouteId, run.Pattern.DirectionId, run.Pattern.StopIds[i], i,
                    run.VehicleId, tripId, left, left - trip.DepSec[i], dwell));
            }
            visits.AddRange(ofRun);

            foreach (var g in ofRun.Where(v => v.StopIndex > 0).GroupBy(v => v.TripId))
            {
                var (first, last) = (g.First(), g.Last());
                var dep = net.Trips[g.Key].DepSec;
                var scheduled = dep[last.StopIndex] - dep[first.StopIndex];
                if (scheduled >= MinRatioScheduledSec) ratios.Add((last.LeftSec - first.LeftSec) / scheduled);
            }
        }

        var inner = visits.Where(v => v.StopIndex > 0).ToList();
        var (headways, headwayRatios, routes) = Regularity(inner, net, fromSec, toSec);
        return new ReplayMetrics
        {
            Visits = visits,
            MovingKmh = moving.ToArray(),
            BetweenStopsKmh = between.ToArray(),
            SegmentTimeCv = segments.Values.Where(t => t.Count >= MinSegmentPasses).Select(t => HeadwayStats.Cv(t)).ToArray(),
            DwellSec = inner.Where(v => v.DwellSec is not null).Select(v => v.DwellSec!.Value).ToArray(),
            DwellFeedback = Feedback(inner),
            DelaySec = inner.Select(v => v.DelaySec).ToArray(),
            StartDelaySec = visits.Where(v => v.StopIndex == 0).Select(v => v.DelaySec).ToArray(),
            TimeRatio = ratios.ToArray(),
            HeadwaySec = headways,
            HeadwayRatio = headwayRatios,
            StandingElsewhereShare = served > 0 ? (standing - standingAtStops) / served : 0,
            StandingAtStopsShare = served > 0 ? standingAtStops / served : 0,
            Routes = routes,
            Episodes = replay.Episodes
                .Select(e => (e.RouteId, e.MaxSeverity, (e.EndedAt ?? e.StartedAt) - e.StartedAt, e.MinDistanceM)).ToArray(),
        };
    }

    private static (double[] Headways, double[] Ratios, IReadOnlyList<RouteRegularity> Routes) Regularity(
        IReadOnlyList<StopVisit> visits, TransitNetwork net, int fromSec, int toSec)
    {
        var allHeadways = new List<double>();
        var allRatios = new List<double>();
        var routes = new List<RouteRegularity>();

        foreach (var route in visits.GroupBy(v => v.RouteId).OrderBy(g => g.Key))
        {
            var headways = new List<double>();
            var scheduledAll = new List<double>();
            var ratios = new List<double>();
            var cvs = new List<double>();
            var scheduledCvs = new List<double>();

            foreach (var stop in route.GroupBy(v => (v.DirectionId, v.StopId)))
            {
                var scheduled = Gaps(net.TripsFor(route.Key, stop.Key.DirectionId)
                    .SelectMany(t => net.PatternOf(t).StopIds.Select((id, i) => (id, i))
                        .Where(s => s.id == stop.Key.StopId && s.i > 0 && s.i < t.DepSec.Length - 1)
                        .Select(s => (double)t.DepSec[s.i]))
                    .Where(s => s >= fromSec && s <= toSec));

                var observed = Gaps(Passes(stop).Select(v => v.LeftSec));
                if (scheduled.Count == 0 || observed.Count == 0) continue;

                var typical = Distribution.Quantile(scheduled.Order().ToArray(), 0.5);
                headways.AddRange(observed);
                scheduledAll.AddRange(scheduled);
                if (typical > 0) ratios.AddRange(observed.Select(h => h / typical));
                if (observed.Count < 3 || scheduled.Count < 3) continue;
                cvs.Add(HeadwayStats.Cv(observed));
                scheduledCvs.Add(HeadwayStats.Cv(scheduled));
            }
            if (headways.Count == 0) continue;
            allHeadways.AddRange(headways);
            allRatios.AddRange(ratios);
            routes.Add(new RouteRegularity(route.Key, headways.Count,
                cvs.Count > 0 ? cvs.Average() : double.NaN, scheduledCvs.Count > 0 ? scheduledCvs.Average() : double.NaN,
                Distribution.Of(headways).P50, Distribution.Of(scheduledAll).P50,
                ratios.Count > 0 ? ratios.Count(r => r < 0.25) / (double)ratios.Count : 0));
        }
        return (allHeadways.ToArray(), allRatios.ToArray(), routes);
    }

    /// <summary>The visits of one stop in time order, without the matcher seeing the same pass twice.</summary>
    private static List<StopVisit> Passes(IEnumerable<StopVisit> visitsOfStop)
    {
        var passes = new List<StopVisit>();
        foreach (var v in visitsOfStop.OrderBy(v => v.LeftSec))
            if (!passes.Any(p => p.VehicleId == v.VehicleId && v.LeftSec - p.LeftSec < SameVisitSec)) passes.Add(v);
        return passes;
    }

    private static DwellFeedback Feedback(IEnumerable<StopVisit> visits)
    {
        double sxx = 0, sxy = 0, syy = 0;
        int n = 0, groups = 0;
        foreach (var stop in visits.GroupBy(v => (v.RouteId, v.DirectionId, v.StopId)))
        {
            var passes = Passes(stop);
            var pairs = passes.Skip(1).Zip(passes)
                .Where(p => p.First.DwellSec is not null)
                // Passengers gather until the bus arrives, so its own dwell is taken out of the headway.
                .Select(p => (X: p.First.LeftSec - p.First.DwellSec!.Value - p.Second.LeftSec, Y: p.First.DwellSec!.Value))
                .ToList();
            if (pairs.Count < 2) continue;
            var (mx, my) = (pairs.Average(p => p.X), pairs.Average(p => p.Y));
            sxx += pairs.Sum(p => (p.X - mx) * (p.X - mx));
            sxy += pairs.Sum(p => (p.X - mx) * (p.Y - my));
            syy += pairs.Sum(p => (p.Y - my) * (p.Y - my));
            n += pairs.Count;
            groups++;
        }
        var freedom = n - groups - 1;
        if (sxx <= 0 || freedom < 1) return new DwellFeedback(0, 0, n);
        var slope = sxy / sxx;
        return new DwellFeedback(slope, Math.Sqrt(Math.Max(0, syy - slope * sxy) / freedom / sxx), n);
    }

    internal static List<double> Gaps(IEnumerable<double> times)
    {
        var t = times.Order().ToArray();
        var gaps = new List<double>();
        for (var i = 1; i < t.Length; i++) gaps.Add(t[i] - t[i - 1]);
        return gaps;
    }
}
