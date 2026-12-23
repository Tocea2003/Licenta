using Tursib.Transit.Network;

namespace Tursib.Transit.Control;

/// <summary>
/// Control stops chosen from the geometry of each route/direction's canonical pattern: the
/// first stop and the stops nearest to 1/3 and 2/3 of the served length (distance along the
/// shape from the first stop). Holding at a few well-spread stops, rather than everywhere,
/// keeps the trip-time cost down while still resetting the headway several times per trip.
/// Stops are matched by GTFS stop id, so trips on another pattern of the same route still
/// hit the same physical stops.
/// </summary>
public sealed class DefaultControlStopSelector : IControlStopSelector
{
    private readonly Dictionary<(int RouteId, int DirectionId), HashSet<int>> _stopIds = new();

    private readonly bool _holdAtFirstStop;

    /// <param name="holdAtFirstStop">False leaves only the mid-route control stops, as the live control does.</param>
    public DefaultControlStopSelector(TransitNetwork net, bool holdAtFirstStop = true)
    {
        _holdAtFirstStop = holdAtFirstStop;
        ArgumentNullException.ThrowIfNull(net);
        foreach (var routeId in net.RouteIds)
        {
            foreach (var dir in net.TripsFor(routeId).Select(t => t.DirectionId).Distinct())
            {
                var pattern = net.CanonicalPattern(routeId, dir);
                if (pattern is null) continue;
                _stopIds[(routeId, dir)] = ControlIndexes(pattern).Select(i => pattern.StopIds[i]).ToHashSet();
            }
        }
    }

    /// <summary>The control stop indexes of a pattern, ascending: 0 and the stops nearest 1/3 and 2/3 of its length.</summary>
    public static IReadOnlyList<int> ControlIndexes(TripPattern pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        var result = new SortedSet<int> { 0 };
        if (pattern.StopCount < 3) return result.ToArray();

        var start = pattern.StopDistM[0];
        var length = pattern.ServedLengthM;
        // Terminus is never a control stop (nothing departs from it), so look at stops 1..n-2.
        foreach (var fraction in new[] { 1.0 / 3.0, 2.0 / 3.0 })
        {
            var target = start + fraction * length;
            var best = -1;
            var bestDiff = double.MaxValue;
            for (var i = 1; i < pattern.StopCount - 1; i++)
            {
                var diff = Math.Abs(pattern.StopDistM[i] - target);
                if (diff < bestDiff - 1e-9) { bestDiff = diff; best = i; }
            }
            if (best > 0) result.Add(best);
        }
        return result.ToArray();
    }

    public bool IsControlStop(int routeId, int directionId, int stopIndex, int stopId) =>
        (_holdAtFirstStop || stopIndex > 0)
        && _stopIds.TryGetValue((routeId, directionId), out var ids) && ids.Contains(stopId);
}
