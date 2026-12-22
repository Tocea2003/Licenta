using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Experiments;

/// <summary>
/// The timetable the metrics compare against: the scheduled departure of a trip at a stop (when
/// the network knows it) and the nominal headway of a route/direction (median gap between
/// scheduled trip starts), which is the fallback when a pair's scheduled gap is unknown.
/// </summary>
public sealed class ScheduleReference
{
    private readonly Func<int, int, double> _headway;
    private readonly IReadOnlyDictionary<string, ScheduledTrip>? _trips;

    private ScheduleReference(Func<int, int, double> headway, IReadOnlyDictionary<string, ScheduledTrip>? trips)
    {
        _headway = headway;
        _trips = trips;
    }

    /// <summary>A reference with one nominal headway for every route/direction and no timetable (hand-built events).</summary>
    public static ScheduleReference Constant(double headwaySec)
    {
        if (!(headwaySec > 0)) throw new ArgumentOutOfRangeException(nameof(headwaySec));
        return new ScheduleReference((_, _) => headwaySec, null);
    }

    /// <summary>The timetable of the trips <paramref name="sc"/> selects (routes, direction, start window).</summary>
    public static ScheduleReference From(TransitNetwork net, SimulationScenario sc)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(sc);

        var routeSet = sc.RouteIds.ToHashSet();
        var headways = net.Trips.Values
            .Where(t => routeSet.Contains(t.RouteId)
                        && (sc.DirectionId is not int d || t.DirectionId == d)
                        && t.StartSec >= sc.StartSec && t.StartSec <= sc.EndSec)
            .GroupBy(t => (t.RouteId, t.DirectionId))
            .ToDictionary(g => g.Key, g => MedianGap(g.Select(t => (double)t.StartSec)));

        return new ScheduleReference((r, d) => headways.GetValueOrDefault((r, d), 600), net.Trips);
    }

    /// <summary>Nominal headway of a route/direction, seconds.</summary>
    public double HeadwaySec(int routeId, int directionId) => _headway(routeId, directionId);

    /// <summary>Scheduled departure of <paramref name="tripId"/> at pattern index <paramref name="stopIndex"/>, if known.</summary>
    public double? ScheduledDepSec(string tripId, int stopIndex)
    {
        if (_trips is null || !_trips.TryGetValue(tripId, out var trip)) return null;
        return stopIndex >= 0 && stopIndex < trip.DepSec.Length ? trip.DepSec[stopIndex] : null;
    }

    /// <summary>Scheduled first departure to scheduled last arrival of a trip, if known.</summary>
    public double? ScheduledDurationSec(string tripId) =>
        _trips is not null && _trips.TryGetValue(tripId, out var trip) ? trip.EndSec - trip.StartSec : null;

    private static double MedianGap(IEnumerable<double> starts)
    {
        var sorted = starts.Order().ToList();
        if (sorted.Count < 2) return 600;
        var gaps = new List<double>();
        for (var i = 1; i < sorted.Count; i++) gaps.Add(sorted[i] - sorted[i - 1]);
        gaps.Sort();
        return Math.Max(60, gaps[gaps.Count / 2]);
    }
}
