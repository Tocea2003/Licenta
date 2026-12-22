using Tursib.Transit.Simulation;

namespace Tursib.Transit.Experiments;

/// <summary>
/// Metrics of one simulation run, computed from its <see cref="StopEvent"/>s alone (so they are
/// the same for a recorded run, a replayed one or hand-built events).
/// </summary>
/// <param name="Policy">Label of the holding policy that produced the run.</param>
/// <param name="Seed">Run seed.</param>
/// <param name="HeadwayCv">Coefficient of variation of departure headways, averaged over stops.</param>
/// <param name="MeanWaitSec">Mean passenger waiting time E[H²]/(2E[H]), averaged over stops.</param>
/// <param name="ExcessWaitSec">Mean wait minus the wait the timetable itself implies (same stops, scheduled headways).</param>
/// <param name="BunchingEpisodes">Number of bunching episodes (see <see cref="MetricsCalculator"/>).</param>
/// <param name="MeanHoldSec">Total hold per trip, averaged over trips.</param>
/// <param name="MeanTripTimeSec">First scheduled departure to last arrival, averaged over completed trips.</param>
/// <param name="HeadwayDeviation">
/// RMS of (departure headway minus the pair's scheduled headway) over the mean scheduled headway,
/// averaged over stops: irregularity against the timetable. Equals the CV's meaning on a regular
/// line, but stays 0 for an uneven timetable that is run exactly.
/// </param>
/// <param name="ScheduledHeadwayCv">The CV of the timetable itself at the same stops (the CV of a perfectly punctual run).</param>
/// <param name="ScheduledWaitSec">The mean wait the timetable implies at the same stops.</param>
/// <param name="ScheduledTripTimeSec">Scheduled first departure to scheduled last arrival, same trips as <paramref name="MeanTripTimeSec"/>.</param>
public sealed record ExperimentMetrics(
    string Policy,
    int Seed,
    double HeadwayCv,
    double MeanWaitSec,
    double ExcessWaitSec,
    int BunchingEpisodes,
    double MeanHoldSec,
    double MeanTripTimeSec,
    double HeadwayDeviation = double.NaN,
    double ScheduledHeadwayCv = double.NaN,
    double ScheduledWaitSec = double.NaN,
    double ScheduledTripTimeSec = double.NaN);

/// <summary>
/// Computes <see cref="ExperimentMetrics"/> from stop events. Definitions (the same ones the
/// thesis reports):
/// <list type="bullet">
/// <item><b>Departure headway</b> at a stop: <c>DepSec</c> of a vehicle minus <c>DepSec</c> of
/// the previous vehicle of the same (route, direction) at the same physical stop, whatever
/// pattern each runs (branches and short trips give the same stop different indexes), vehicles
/// ordered by departure time. Stops where every trip begins (terminals, where buses are
/// dispatched on the timetable) and a trip's last stop (an arrival, not a departure) are
/// excluded; trips that begin at a stop others pass through do count there.</item>
/// <item><b>Headway CV</b>: population standard deviation over mean of the headways at one stop,
/// then the average over stops that have at least two headways.</item>
/// <item><b>Mean waiting time</b>: for random passenger arrivals, E[W] = E[H²]/(2·E[H]) over the
/// headways of a stop, averaged over stops. <b>Excess wait</b> = that minus the same quantity for
/// the timetable of the same trips at the same stop (in timetable order, so an overtaking does
/// not change the reference). Negative when control runs an uneven timetable more evenly.</item>
/// <item><b>Bunching episode</b>: a pair of consecutive vehicles (leader, follower) of the same
/// route and direction whose departure headway at a stop is below 0.25 × the scheduled headway
/// of that pair (scheduled departure gap, or the route's nominal headway if unknown). Two trips
/// scheduled at the same minute (a doubled departure) are together on purpose and never count.
/// Runs of consecutive stops where the same pair is bunched count as ONE episode; the same pair
/// bunched again after a stop where it was not counts as a new one.</item>
/// <item><b>Mean hold</b>: seconds of hold summed over a trip, averaged over trips.
/// <b>Mean trip time</b>: arrival at the last stop minus the arrival (= scheduled departure) at
/// the first, averaged over trips that reached the last stop; terminal holds are included.</item>
/// </list>
/// </summary>
public static class MetricsCalculator
{
    /// <summary>Headway below this fraction of the scheduled headway counts as bunched.</summary>
    public const double BunchingFraction = 0.25;

    public static ExperimentMetrics Compute(
        string policy, int seed, IReadOnlyList<StopEvent> events, ScheduleReference schedule)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(schedule);

        var lastIndexOfTrip = events
            .GroupBy(e => e.TripId)
            .ToDictionary(g => g.Key, g => g.Max(e => e.StopIndex));

        // Departures grouped per physical stop of a route/direction (and per visit, should a
        // pattern pass the same stop twice), without the stops where every trip begins.
        var perStop = events
            .GroupBy(e => (e.TripId, e.StopId))
            .SelectMany(g => g.OrderBy(e => e.StopIndex).Select((e, visit) => (Event: e, Visit: visit)))
            .Where(x => x.Event.StopIndex < lastIndexOfTrip[x.Event.TripId])
            .GroupBy(x => (x.Event.RouteId, x.Event.DirectionId, x.Event.StopId, x.Visit), x => x.Event)
            .Where(g => g.Any(e => e.StopIndex >= 1));

        var cvs = new List<double>();
        var scheduledCvs = new List<double>();
        var deviations = new List<double>();
        var waits = new List<double>();
        var scheduledWaits = new List<double>();
        var bunched = new List<(string Leader, string Follower, int StopIndex)>();

        foreach (var group in perStop)
        {
            var ordered = group.OrderBy(e => e.DepSec).ThenBy(e => e.TripId, StringComparer.Ordinal).ToList();
            if (ordered.Count < 2) continue;

            var headways = new List<double>();
            var squaredDeviation = 0.0;
            for (var i = 1; i < ordered.Count; i++)
            {
                var leader = ordered[i - 1];
                var follower = ordered[i];
                var h = follower.DepSec - leader.DepSec;
                var s = ScheduledGap(schedule, leader, follower); // negative after an overtaking
                headways.Add(h);
                squaredDeviation += (h - s) * (h - s);
                if (h < BunchingFraction * Math.Abs(s))
                    bunched.Add((leader.TripId, follower.TripId, follower.StopIndex));
            }

            if (headways.Count < 2) continue; // CV and wait need at least two headways at the stop

            var scheduled = ScheduledHeadways(schedule, ordered);
            if (Cv(headways) is double cv) cvs.Add(cv);
            if (Cv(scheduled) is double scheduledCv) scheduledCvs.Add(scheduledCv);
            if (scheduled.Average() is > 0 and var meanScheduled)
                deviations.Add(Math.Sqrt(squaredDeviation / headways.Count) / meanScheduled);
            waits.Add(ExpectedWait(headways));
            scheduledWaits.Add(ExpectedWait(scheduled));
        }

        static double MeanOrNaN(List<double> values) => values.Count > 0 ? values.Average() : double.NaN;
        var meanWait = MeanOrNaN(waits);
        var scheduledWait = MeanOrNaN(scheduledWaits);

        var tripHolds = events.GroupBy(e => e.TripId).Select(g => g.Sum(e => e.HoldSec)).ToList();
        var tripTimes = events
            .GroupBy(e => e.TripId)
            .Select(g => (First: g.OrderBy(e => e.StopIndex).First(), Last: g.OrderBy(e => e.StopIndex).Last()))
            .Where(p => p.Last.StopIndex > 0 && p.First.StopIndex == 0)
            .ToList();

        return new ExperimentMetrics(
            policy,
            seed,
            MeanOrNaN(cvs),
            meanWait,
            meanWait - scheduledWait,
            CountEpisodes(bunched),
            tripHolds.Count > 0 ? tripHolds.Average() : 0,
            MeanOrNaN(tripTimes.Select(p => p.Last.ArrSec - p.First.ArrSec).ToList()),
            MeanOrNaN(deviations),
            MeanOrNaN(scheduledCvs),
            scheduledWait,
            MeanOrNaN(tripTimes.Select(p => schedule.ScheduledDurationSec(p.First.TripId)).OfType<double>().ToList()));
    }

    /// <summary>Population standard deviation over mean; null when the mean is not positive.</summary>
    private static double? Cv(IReadOnlyList<double> headways)
    {
        var mean = headways.Average();
        if (!(mean > 0)) return null;
        return Math.Sqrt(headways.Sum(h => (h - mean) * (h - mean)) / headways.Count) / mean;
    }

    /// <summary>E[H²]/(2·E[H]) of a list of headways: the mean wait of passengers who arrive at random.</summary>
    public static double ExpectedWait(IReadOnlyList<double> headways)
    {
        var sum = headways.Sum();
        return sum > 0 ? headways.Sum(h => h * h) / (2 * sum) : 0;
    }

    /// <summary>
    /// Scheduled departure of the follower minus the leader's at this stop: 0 for a doubled
    /// departure, negative when the follower was scheduled first. Nominal headway if unknown.
    /// </summary>
    private static double ScheduledGap(ScheduleReference schedule, StopEvent leader, StopEvent follower)
    {
        var a = schedule.ScheduledDepSec(leader.TripId, leader.StopIndex);
        var b = schedule.ScheduledDepSec(follower.TripId, follower.StopIndex);
        if (a is double sa && b is double sb) return sb - sa;
        return schedule.HeadwaySec(follower.RouteId, follower.DirectionId);
    }

    /// <summary>The timetable headways of these departures of one stop, in timetable order (nominal if any time is unknown).</summary>
    private static List<double> ScheduledHeadways(ScheduleReference schedule, List<StopEvent> departures)
    {
        var times = departures.Select(e => schedule.ScheduledDepSec(e.TripId, e.StopIndex)).OfType<double>().Order().ToList();
        if (times.Count < departures.Count)
            return Enumerable.Repeat(schedule.HeadwaySec(departures[0].RouteId, departures[0].DirectionId), departures.Count - 1).ToList();
        return times.Skip(1).Select((t, i) => t - times[i]).ToList();
    }

    /// <summary>Counts runs of consecutive stop indexes per (leader, follower) pair.</summary>
    private static int CountEpisodes(List<(string Leader, string Follower, int StopIndex)> bunched)
    {
        var episodes = 0;
        foreach (var pair in bunched.GroupBy(b => (b.Leader, b.Follower)))
        {
            var previous = int.MinValue;
            foreach (var index in pair.Select(b => b.StopIndex).Distinct().Order())
            {
                if (index != previous + 1) episodes++;
                previous = index;
            }
        }
        return episodes;
    }
}
