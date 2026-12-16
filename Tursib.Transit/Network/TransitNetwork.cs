using Tursib.Transit.Geometry;

namespace Tursib.Transit.Network;

/// <summary>
/// The scheduled network of one service day: stops, shapes, stopping patterns and the
/// trips that run that day. Immutable once built (by <see cref="TransitNetworkBuilder"/> or
/// <see cref="TransitNetworkDto"/>), so it can be shared between threads.
/// </summary>
public sealed partial class TransitNetwork
{
    private static readonly IReadOnlyList<ScheduledTrip> NoTrips = Array.Empty<ScheduledTrip>();

    private readonly Dictionary<(int RouteId, int DirectionId), ScheduledTrip[]> _tripsByRouteDirection;
    private readonly Dictionary<int, ScheduledTrip[]> _tripsByRoute;
    private readonly Dictionary<(int RouteId, int DirectionId), TripPattern> _canonical;

    internal TransitNetwork(
        DateOnly serviceDate,
        IReadOnlyDictionary<int, StopInfo> stops,
        IReadOnlyDictionary<string, ShapeGeometry> shapes,
        IReadOnlyDictionary<string, TripPattern> patterns,
        IReadOnlyDictionary<string, ScheduledTrip> trips)
    {
        ServiceDate = serviceDate;
        Stops = stops;
        Shapes = shapes;
        Patterns = patterns;
        Trips = trips;

        static int Compare(ScheduledTrip a, ScheduledTrip b)
        {
            var c = a.StartSec.CompareTo(b.StartSec);
            return c != 0 ? c : string.CompareOrdinal(a.TripId, b.TripId);
        }

        _tripsByRouteDirection = trips.Values
            .GroupBy(t => (t.RouteId, t.DirectionId))
            .ToDictionary(g => g.Key, g => { var a = g.ToArray(); Array.Sort(a, Compare); return a; });
        _tripsByRoute = trips.Values
            .GroupBy(t => t.RouteId)
            .ToDictionary(g => g.Key, g => { var a = g.ToArray(); Array.Sort(a, Compare); return a; });
        RouteIds = _tripsByRoute.Keys.Order().ToArray();

        // Canonical pattern per route/direction: most trips, then longest served length,
        // then most stops, then pattern id (deterministic).
        var tripCounts = trips.Values.GroupBy(t => t.PatternId).ToDictionary(g => g.Key, g => g.Count());
        _canonical = patterns.Values
            .GroupBy(p => (p.RouteId, p.DirectionId))
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(p => tripCounts.GetValueOrDefault(p.PatternId))
                      .ThenByDescending(p => p.ServedLengthM)
                      .ThenByDescending(p => p.StopCount)
                      .ThenBy(p => p.PatternId, StringComparer.Ordinal)
                      .First());
    }

    public DateOnly ServiceDate { get; }

    public IReadOnlyDictionary<int, StopInfo> Stops { get; }

    public IReadOnlyDictionary<string, ShapeGeometry> Shapes { get; }

    public IReadOnlyDictionary<string, TripPattern> Patterns { get; }

    public IReadOnlyDictionary<string, ScheduledTrip> Trips { get; }

    /// <summary>Routes with at least one trip that day, ascending.</summary>
    public IReadOnlyCollection<int> RouteIds { get; }

    /// <summary>Trips of a route (one direction, or both when <paramref name="directionId"/> is null), ordered by start time.</summary>
    public IReadOnlyList<ScheduledTrip> TripsFor(int routeId, int? directionId = null)
    {
        if (directionId is int dir)
            return _tripsByRouteDirection.TryGetValue((routeId, dir), out var byDir) ? byDir : NoTrips;
        return _tripsByRoute.TryGetValue(routeId, out var all) ? all : NoTrips;
    }

    /// <summary>The pattern most trips of the route/direction follow (ties: the longest).</summary>
    public TripPattern? CanonicalPattern(int routeId, int directionId) =>
        _canonical.GetValueOrDefault((routeId, directionId));

    public TripPattern PatternOf(ScheduledTrip trip) => Patterns[trip.PatternId];

    public ShapeGeometry ShapeOf(TripPattern pattern) => Shapes[pattern.ShapeId];
}
