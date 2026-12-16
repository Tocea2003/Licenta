using System.Security.Cryptography;
using System.Text;
using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;

namespace Tursib.Transit.Network;

/// <summary>
/// Builds the <see cref="TransitNetwork"/> of one service day from raw GTFS rows.
/// <list type="bullet">
/// <item>Only trips whose service id is active that day are kept.</item>
/// <item>Stop times are ordered by stop_sequence; trips with fewer than 2 usable stop times are skipped.</item>
/// <item>Times are made non-decreasing (clamped, with a warning).</item>
/// <item>Trips with the same route, direction, shape and stop sequence share a pattern; the
/// stops of a pattern are placed on its shape once, never before the previous stop, so stop
/// distances are non-decreasing and loops / out-and-back shapes work (see <see cref="StopDistanceSolver"/>).</item>
/// <item>A trip without a usable shape gets one synthesized from its stop coordinates.</item>
/// </list>
/// Problems are reported in <c>warnings</c> rather than thrown: a bad trip must not take the
/// whole day down.
/// </summary>
public static class TransitNetworkBuilder
{
    /// <summary>A stop further than this from its shape is reported (the distance is still used).</summary>
    public const double MaxStopOffsetM = 100;

    public static TransitNetwork Build(
        GtfsSnapshot gtfs,
        DateOnly serviceDate,
        IReadOnlySet<string> activeServiceIds,
        ICollection<string>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(gtfs);
        ArgumentNullException.ThrowIfNull(activeServiceIds);
        var warn = warnings ?? new List<string>();

        var allStops = new Dictionary<int, StopInfo>();
        foreach (var stop in gtfs.Stops)
        {
            if (!allStops.TryAdd(stop.StopId, stop))
                warn.Add($"Stop {stop.StopId} appears more than once; the first row is used.");
        }

        var tripRows = new Dictionary<string, GtfsTripRow>(StringComparer.Ordinal);
        foreach (var trip in gtfs.Trips)
        {
            if (trip.ServiceId is null || !activeServiceIds.Contains(trip.ServiceId)) continue;
            if (!tripRows.TryAdd(trip.TripId, trip))
                warn.Add($"Trip {trip.TripId} appears more than once; the first row is used.");
        }

        var stopTimesByTrip = gtfs.StopTimes
            .Where(st => tripRows.ContainsKey(st.TripId))
            .GroupBy(st => st.TripId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(st => st.StopSequence).ToList(), StringComparer.Ordinal);

        var referencedShapeIds = tripRows.Values
            .Select(t => t.ShapeId)
            .Where(id => !string.IsNullOrEmpty(id))
            .ToHashSet(StringComparer.Ordinal);
        var shapePointsById = gtfs.ShapePoints
            .Where(p => referencedShapeIds.Contains(p.ShapeId))
            .GroupBy(p => p.ShapeId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(p => p.Sequence).Select(p => new GeoPoint(p.Lat, p.Lon)).ToList(), StringComparer.Ordinal);

        var ctx = new BuildContext(allStops, shapePointsById, warn);
        var trips = new Dictionary<string, ScheduledTrip>(StringComparer.Ordinal);

        foreach (var trip in tripRows.Values.OrderBy(t => t.TripId, StringComparer.Ordinal))
        {
            var scheduled = BuildTrip(trip, stopTimesByTrip.GetValueOrDefault(trip.TripId), ctx);
            if (scheduled is not null)
                trips.Add(scheduled.TripId, scheduled);
        }

        // Patterns are only created for trips that were kept; stops and shapes are limited to them
        var patterns = ctx.Patterns;
        var usedStops = patterns.Values.SelectMany(p => p.StopIds).ToHashSet();
        var stops = allStops.Values.Where(s => usedStops.Contains(s.StopId)).ToDictionary(s => s.StopId);
        var shapes = patterns.Values
            .Select(p => p.ShapeId)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(id => id, id => ctx.Shapes[id], StringComparer.Ordinal);

        return new TransitNetwork(serviceDate, stops, shapes, patterns, trips);
    }

    private static ScheduledTrip? BuildTrip(GtfsTripRow trip, List<GtfsStopTimeRow>? rows, BuildContext ctx)
    {
        var stopIds = new List<int>();
        var arr = new List<int>();
        var dep = new List<int>();
        int badTimes = 0, unknownStops = 0;

        foreach (var row in rows ?? [])
        {
            var a = GtfsTime.ParseSeconds(row.ArrivalTime);
            var d = GtfsTime.ParseSeconds(row.DepartureTime);
            if (a < 0 && d < 0) { badTimes++; continue; }
            if (a < 0) a = d;
            if (d < 0) d = a;
            if (!ctx.AllStops.ContainsKey(row.StopId)) { unknownStops++; continue; }

            stopIds.Add(row.StopId);
            arr.Add(a);
            dep.Add(d);
        }

        if (badTimes > 0)
            ctx.Warn.Add($"Trip {trip.TripId}: {badTimes} stop time(s) without a valid time were dropped.");
        if (unknownStops > 0)
            ctx.Warn.Add($"Trip {trip.TripId}: {unknownStops} stop time(s) reference unknown stops and were dropped.");
        if (stopIds.Count < 2)
        {
            ctx.Warn.Add($"Trip {trip.TripId} skipped: {stopIds.Count} usable stop time(s), at least 2 needed.");
            return null;
        }

        // Non-decreasing times: arrival >= previous departure, departure >= arrival
        var clamped = false;
        for (var i = 0; i < stopIds.Count; i++)
        {
            if (i > 0 && arr[i] < dep[i - 1]) { arr[i] = dep[i - 1]; clamped = true; }
            if (dep[i] < arr[i]) { dep[i] = arr[i]; clamped = true; }
        }
        if (clamped)
            ctx.Warn.Add($"Trip {trip.TripId}: times went backwards and were clamped to be non-decreasing.");

        var pattern = ctx.GetOrCreatePattern(trip, stopIds);
        if (pattern is null) return null;

        return new ScheduledTrip(trip.TripId, trip.RouteId, trip.DirectionId, trip.ServiceId,
            pattern.PatternId, arr.ToArray(), dep.ToArray());
    }

    private sealed class BuildContext(
        IReadOnlyDictionary<int, StopInfo> allStops,
        IReadOnlyDictionary<string, List<GeoPoint>> shapePoints,
        ICollection<string> warn)
    {
        private readonly Dictionary<string, ShapeGeometry?> _feedShapes = new(StringComparer.Ordinal);
        private readonly Dictionary<(int RouteId, int DirectionId, string Key), TripPattern?> _byKey = new();

        public IReadOnlyDictionary<int, StopInfo> AllStops => allStops;
        public ICollection<string> Warn => warn;
        public Dictionary<string, TripPattern> Patterns { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ShapeGeometry> Shapes { get; } = new(StringComparer.Ordinal);

        public TripPattern? GetOrCreatePattern(GtfsTripRow trip, List<int> stopIds)
        {
            var key = $"{trip.ShapeId}|{string.Join(',', stopIds)}";
            var fullKey = (trip.RouteId, trip.DirectionId, key);
            if (_byKey.TryGetValue(fullKey, out var existing))
            {
                if (existing is null)
                    warn.Add($"Trip {trip.TripId} skipped: its pattern has no usable geometry.");
                return existing;
            }

            var patternId = NewPatternId(trip.RouteId, trip.DirectionId, key);
            var positions = stopIds.Select(id => allStops[id].Position).ToList();

            var shape = string.IsNullOrEmpty(trip.ShapeId) ? null : FeedShape(trip.ShapeId);
            if (shape is null)
            {
                try
                {
                    shape = new ShapeGeometry($"stops:{patternId}", positions);
                }
                catch (ArgumentException)
                {
                    warn.Add($"Trip {trip.TripId} skipped: no usable shape and all its stops are at the same position.");
                    _byKey[fullKey] = null;
                    return null;
                }
                warn.Add(string.IsNullOrEmpty(trip.ShapeId)
                    ? $"Pattern {patternId} (route {trip.RouteId}, direction {trip.DirectionId}): trips have no shape_id; shape synthesized from stops."
                    : $"Pattern {patternId} (route {trip.RouteId}, direction {trip.DirectionId}): shape {trip.ShapeId} is unusable; shape synthesized from stops.");
            }
            Shapes.TryAdd(shape.ShapeId, shape);

            var (dist, offsets) = StopDistanceSolver.Solve(shape, positions);
            for (var i = 0; i < offsets.Length; i++)
            {
                if (offsets[i] > MaxStopOffsetM)
                    warn.Add($"Pattern {patternId}: stop {stopIds[i]} (#{i + 1}) is {offsets[i]:F0} m from shape {shape.ShapeId}.");
            }

            var pattern = new TripPattern(patternId, trip.RouteId, trip.DirectionId, shape.ShapeId, stopIds.ToArray(), dist);
            _byKey[fullKey] = pattern;
            Patterns.Add(patternId, pattern);
            return pattern;
        }

        private ShapeGeometry? FeedShape(string shapeId)
        {
            if (_feedShapes.TryGetValue(shapeId, out var cached)) return cached;

            ShapeGeometry? shape = null;
            if (!shapePoints.TryGetValue(shapeId, out var points))
            {
                warn.Add($"Shape {shapeId} is referenced by trips but has no points.");
            }
            else
            {
                try { shape = new ShapeGeometry(shapeId, points); }
                catch (ArgumentException) { warn.Add($"Shape {shapeId} has fewer than 2 distinct points."); }
            }
            _feedShapes[shapeId] = shape;
            return shape;
        }

        /// <summary>
        /// "{routeId}-{directionId}-{8 hex}" from a hash of shape + stop sequence, so the id of a
        /// pattern is the same on every day it runs (and across rebuilds).
        /// </summary>
        private string NewPatternId(int routeId, int directionId, string key)
        {
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..8];
            var id = $"{routeId}-{directionId}-{hash}";
            for (var n = 2; Patterns.ContainsKey(id); n++)
                id = $"{routeId}-{directionId}-{hash}-{n}";
            return id;
        }
    }
}
