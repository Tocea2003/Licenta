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
public sealed record ExperimentMetrics(
    string Policy,
    int Seed,
    double HeadwayCv,
    double MeanWaitSec,
    double ExcessWaitSec,
    int BunchingEpisodes,
    double MeanHoldSec,
    double MeanTripTimeSec);

/// <summary>
/// Computes <see cref="ExperimentMetrics"/> from stop events. Definitions (the same ones the
/// thesis reports):
/// <list type="bullet">
/// <item><b>Departure headway</b> at a stop: <c>DepSec</c> of a vehicle minus <c>DepSec</c> of
/// the previous vehicle of the same (route, direction) at the same stop (same pattern index and
/// stop id), vehicles ordered by departure time. The first stop (the terminal where buses are
/// dispatched on the timetable) and the last stop (an arrival, not a departure) are excluded.</item>
/// <item><b>Headway CV</b>: population standard deviation over mean of the headways at one stop,
/// then the average over stops that have at least two headways.</item>
/// <item><b>Mean waiting time</b>: for random passenger arrivals, E[W] = E[H²]/(2·E[H]) over the
/// headways of a stop, averaged over stops. <b>Excess wait</b> = that minus the same quantity for
/// the scheduled headways of the same vehicle pairs.</item>
/// <item><b>Bunching episode</b>: a pair of consecutive vehicles (leader, follower) of the same
/// route and direction whose departure headway at a stop is below 0.25 × the scheduled headway
/// of that pair (scheduled departure gap, or the route's nominal headway if unknown). Runs of
/// consecutive stops where the same pair is bunched count as ONE episode; the same pair bunched
/// again after a stop where it was not counts as a new one.</item>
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

        // Departures at interior stops, grouped per physical stop of a route/direction.
        var perStop = events
            .Where(e => e.StopIndex >= 1 && e.StopIndex < lastIndexOfTrip[e.TripId])
            .GroupBy(e => (e.RouteId, e.DirectionId, e.StopIndex, e.StopId));

        var cvs = new List<double>();
        var waits = new List<double>();
        var scheduledWaits = new List<double>();
        var bunched = new List<(string Leader, string Follower, int StopIndex)>();

        foreach (var group in perStop)
        {
            var ordered = group.OrderBy(e => e.DepSec).ThenBy(e => e.TripId, StringComparer.Ordinal).ToList();
            if (ordered.Count < 2) continue;

            var headways = new List<double>();
            var scheduled = new List<double>();
            for (var i = 1; i < ordered.Count; i++)
            {
                var leader = ordered[i - 1];
                var follower = ordered[i];
                var h = follower.DepSec - leader.DepSec;
                var s = ScheduledGap(schedule, leader, follower);
                headways.Add(h);
                scheduled.Add(s);
                if (h < BunchingFraction * s)
                    bunched.Add((leader.TripId, follower.TripId, group.Key.StopIndex));
            }

            if (headways.Count < 2) continue; // CV and wait need at least two headways at the stop

            var mean = headways.Average();
            if (mean > 0)
            {
                var variance = headways.Sum(h => (h - mean) * (h - mean)) / headways.Count;
                cvs.Add(Math.Sqrt(variance) / mean);
            }
            waits.Add(ExpectedWait(headways));
            scheduledWaits.Add(ExpectedWait(scheduled));
        }

        var meanWait = waits.Count > 0 ? waits.Average() : double.NaN;
        var excess = waits.Count > 0 ? meanWait - scheduledWaits.Average() : double.NaN;

        var tripHolds = events.GroupBy(e => e.TripId).Select(g => g.Sum(e => e.HoldSec)).ToList();
        var tripTimes = events
            .GroupBy(e => e.TripId)
            .Select(g => (First: g.OrderBy(e => e.StopIndex).First(), Last: g.OrderBy(e => e.StopIndex).Last()))
            .Where(p => p.Last.StopIndex > 0 && p.First.StopIndex == 0)
            .Select(p => p.Last.ArrSec - p.First.ArrSec)
            .ToList();

        return new ExperimentMetrics(
            policy,
            seed,
            cvs.Count > 0 ? cvs.Average() : double.NaN,
            meanWait,
            excess,
            CountEpisodes(bunched),
            tripHolds.Count > 0 ? tripHolds.Average() : 0,
            tripTimes.Count > 0 ? tripTimes.Average() : double.NaN);
    }

    /// <summary>E[H²]/(2·E[H]) of a list of headways: the mean wait of passengers who arrive at random.</summary>
    public static double ExpectedWait(IReadOnlyList<double> headways)
    {
        var sum = headways.Sum();
        return sum > 0 ? headways.Sum(h => h * h) / (2 * sum) : 0;
    }

    private static double ScheduledGap(ScheduleReference schedule, StopEvent leader, StopEvent follower)
    {
        var a = schedule.ScheduledDepSec(leader.TripId, leader.StopIndex);
        var b = schedule.ScheduledDepSec(follower.TripId, follower.StopIndex);
        if (a is double sa && b is double sb && sb - sa > 0) return sb - sa;
        return schedule.HeadwaySec(follower.RouteId, follower.DirectionId);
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
