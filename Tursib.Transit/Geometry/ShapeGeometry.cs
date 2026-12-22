namespace Tursib.Transit.Geometry;

/// <summary>
/// Result of projecting a point onto a shape.
/// </summary>
/// <param name="DistanceAlongM">Distance from the start of the shape to the projected point, metres.</param>
/// <param name="OffsetM">Distance from the point to the shape (to the projected point), metres.</param>
/// <param name="SegmentIndex">Index of the segment (Points[i] → Points[i+1]) the projection lies on.</param>
/// <param name="BearingDeg">Bearing of that segment, degrees clockwise from north.</param>
public readonly record struct ShapeProjection(double DistanceAlongM, double OffsetM, int SegmentIndex, double BearingDeg)
{
    /// <summary>The projected point itself (on the shape).</summary>
    public GeoPoint Point { get; init; }
}

/// <summary>
/// A GTFS shape as a polyline with cumulative distances (the feed has no
/// shape_dist_traveled, so distances are computed here). Positions along the shape are
/// expressed in metres from its first point; this is the 1-D coordinate every later
/// component (simulator, matcher, headways) works in.
/// </summary>
public sealed class ShapeGeometry
{
    private readonly GeoPoint[] _points;
    private readonly double[] _cumulative;
    private readonly double[] _segmentBearings;

    public ShapeGeometry(string shapeId, IReadOnlyList<GeoPoint> points)
    {
        ArgumentNullException.ThrowIfNull(shapeId);
        ArgumentNullException.ThrowIfNull(points);

        var deduped = new List<GeoPoint>(points.Count);
        foreach (var p in points)
        {
            if (!double.IsFinite(p.Lat) || !double.IsFinite(p.Lon))
                throw new ArgumentException($"Shape {shapeId} has a non-finite coordinate.", nameof(points));
            if (deduped.Count == 0 || deduped[^1] != p)
                deduped.Add(p);
        }
        if (deduped.Count < 2)
            throw new ArgumentException($"Shape {shapeId} needs at least 2 distinct consecutive points.", nameof(points));

        ShapeId = shapeId;
        _points = deduped.ToArray();
        _cumulative = new double[_points.Length];
        _segmentBearings = new double[_points.Length - 1];
        for (var i = 1; i < _points.Length; i++)
        {
            _cumulative[i] = _cumulative[i - 1] + Geodesy.HaversineM(_points[i - 1], _points[i]);
            _segmentBearings[i - 1] = Geodesy.BearingDeg(_points[i - 1], _points[i]);
        }
    }

    public string ShapeId { get; }

    /// <summary>The points, with consecutive duplicates removed.</summary>
    public IReadOnlyList<GeoPoint> Points => _points;

    /// <summary>Distance from the first point to each point, metres (same length as <see cref="Points"/>).</summary>
    public IReadOnlyList<double> CumulativeM => _cumulative;

    public double LengthM => _cumulative[^1];

    public int SegmentCount => _points.Length - 1;

    /// <summary>
    /// Nearest point of the shape to <paramref name="p"/>, restricted to the part of the
    /// shape between <paramref name="fromM"/> and <paramref name="toM"/> along it. The
    /// window is what makes loops and out-and-back shapes work: a stop on the return leg is
    /// searched only after the previous stop, so it cannot snap to the outbound leg that
    /// passes on the other side of the street. Ties go to the earliest position. A non-finite
    /// point is infinitely far away (<see cref="ShapeProjection.OffsetM"/> is +∞).
    /// </summary>
    public ShapeProjection Project(GeoPoint p, double fromM = 0, double toM = double.PositiveInfinity)
    {
        var length = LengthM;
        var from = double.IsNaN(fromM) ? 0 : Math.Clamp(fromM, 0, length);
        var to = double.IsNaN(toM) ? length : Math.Clamp(toM, from, length);

        var first = SegmentIndexAt(from);
        var bestOffset = double.PositiveInfinity;
        var best = new ShapeProjection(from, bestOffset, first, _segmentBearings[first]) { Point = PointAt(from) };

        for (var i = first; i < _points.Length - 1 && _cumulative[i] <= to; i++)
        {
            var segStart = _cumulative[i];
            var segLen = _cumulative[i + 1] - segStart;
            double tMin = 0, tMax = 0;
            if (segLen > 0)
            {
                tMin = Math.Max(0, (from - segStart) / segLen);
                tMax = Math.Min(1, (to - segStart) / segLen);
                if (tMin > tMax) continue;
            }

            var proj = ProjectOnSegment(i, p, tMin, tMax);
            if (proj.OffsetM < bestOffset)
            {
                bestOffset = proj.OffsetM;
                best = proj;
            }
        }

        return best;
    }

    /// <summary>
    /// Every place where the shape passes locally closest to <paramref name="p"/> (local
    /// minima of the distance to the shape), ordered by distance along the shape. A loop or an
    /// out-and-back shape passes a stop more than once; callers choose between the passes
    /// (the network builder does so for all stops of a pattern at once).
    /// </summary>
    public IReadOnlyList<ShapeProjection> LocalMinima(GeoPoint p, double maxOffsetM = double.PositiveInfinity)
    {
        var n = _points.Length - 1;
        var perSegment = new ShapeProjection[n];
        for (var i = 0; i < n; i++)
            perSegment[i] = ProjectOnSegment(i, p, 0, 1);

        var result = new List<ShapeProjection>();
        for (var i = 0; i < n; i++)
        {
            var off = perSegment[i].OffsetM;
            if (off > maxOffsetM) continue;
            if (i > 0 && perSegment[i - 1].OffsetM < off) continue;
            if (i < n - 1 && perSegment[i + 1].OffsetM < off) continue;

            // The same vertex reached from both of its segments
            if (result.Count > 0 && perSegment[i].DistanceAlongM - result[^1].DistanceAlongM < 0.5)
            {
                if (off < result[^1].OffsetM) result[^1] = perSegment[i];
                continue;
            }
            result.Add(perSegment[i]);
        }
        return result;
    }

    /// <summary>Projection onto segment i with the parameter t clamped to [tMin, tMax].</summary>
    private ShapeProjection ProjectOnSegment(int i, GeoPoint p, double tMin, double tMax)
    {
        var a = _points[i];
        var b = Geodesy.ToLocal(a, _points[i + 1]);
        var q = Geodesy.ToLocal(a, p);
        var len2 = b.X * b.X + b.Y * b.Y;
        var t = len2 > 0 ? (q.X * b.X + q.Y * b.Y) / len2 : 0;
        t = Math.Clamp(t, tMin, tMax);

        var dx = q.X - t * b.X;
        var dy = q.Y - t * b.Y;
        var segStart = _cumulative[i];
        var segLen = _cumulative[i + 1] - segStart;
        return new ShapeProjection(segStart + t * segLen, Math.Sqrt(dx * dx + dy * dy), i, _segmentBearings[i])
        {
            Point = Geodesy.FromLocal(a, new LocalPoint(t * b.X, t * b.Y))
        };
    }

    /// <summary>The point at <paramref name="distM"/> metres along the shape (clamped to the shape).</summary>
    public GeoPoint PointAt(double distM)
    {
        var d = Math.Clamp(double.IsNaN(distM) ? 0 : distM, 0, LengthM);
        var i = SegmentIndexAt(d);
        var segLen = _cumulative[i + 1] - _cumulative[i];
        var t = segLen > 0 ? (d - _cumulative[i]) / segLen : 0;
        return Geodesy.Lerp(_points[i], _points[i + 1], t);
    }

    /// <summary>Direction of travel at <paramref name="distM"/>; at a vertex, the bearing of the segment that starts there.</summary>
    public double BearingAt(double distM) =>
        _segmentBearings[SegmentIndexAt(Math.Clamp(double.IsNaN(distM) ? 0 : distM, 0, LengthM))];

    /// <summary>Index of the segment containing <paramref name="distM"/> (the last segment for the end point).</summary>
    public int SegmentIndexAt(double distM)
    {
        var idx = Array.BinarySearch(_cumulative, distM);
        // Exact hit: segment starting at that vertex. Otherwise ~idx is the first vertex past distM.
        var i = idx >= 0 ? idx : ~idx - 1;
        return Math.Clamp(i, 0, _points.Length - 2);
    }
}
