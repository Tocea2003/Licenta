using Tursib.Transit.Geometry;

namespace Tursib.Transit.Network;

/// <summary>
/// Places the stops of a pattern along its shape. Each stop may be passed more than once
/// (loops, out-and-back shapes, a terminus that lies on the closing segment of a loop), so
/// every local minimum of the stop-to-shape distance is a candidate, and a dynamic program
/// chooses one candidate per stop such that the distances never decrease and the total
/// offset is minimal. This is the forward-window rule (a stop is searched only after the
/// previous one) applied to the whole pattern at once instead of greedily: a greedy search
/// lets one ambiguous stop (e.g. the first stop of a loop, equally close to the start and the
/// end of the shape) push every later stop to the end of the shape.
/// </summary>
internal static class StopDistanceSolver
{
    /// <summary>Candidates further than this beyond a stop's best offset are ignored.</summary>
    public const double CandidateSlackM = 250;

    /// <summary>Upper bound on candidates per stop (the closest ones are kept).</summary>
    public const int MaxCandidatesPerStop = 8;

    public static (double[] DistM, double[] OffsetM) Solve(ShapeGeometry shape, IReadOnlyList<GeoPoint> stops)
    {
        return SolveGlobal(shape, stops) ?? SolveGreedy(shape, stops);
    }

    /// <summary>Greedy forward window: each stop is projected after the previous one.</summary>
    internal static (double[] DistM, double[] OffsetM) SolveGreedy(ShapeGeometry shape, IReadOnlyList<GeoPoint> stops)
    {
        var dist = new double[stops.Count];
        var offset = new double[stops.Count];
        var prev = 0.0;
        for (var i = 0; i < stops.Count; i++)
        {
            var proj = shape.Project(stops[i], fromM: prev);
            dist[i] = Math.Max(prev, proj.DistanceAlongM);
            offset[i] = proj.OffsetM;
            prev = dist[i];
        }
        return (dist, offset);
    }

    private static (double[] DistM, double[] OffsetM)? SolveGlobal(ShapeGeometry shape, IReadOnlyList<GeoPoint> stops)
    {
        var n = stops.Count;
        if (n == 0) return ([], []);

        var candidates = new ShapeProjection[n][];
        for (var i = 0; i < n; i++)
        {
            var all = shape.LocalMinima(stops[i]);
            if (all.Count == 0) return null;
            var best = all.Min(c => c.OffsetM);
            candidates[i] = all
                .Where(c => c.OffsetM <= best + CandidateSlackM)
                .OrderBy(c => c.OffsetM)
                .Take(MaxCandidatesPerStop)
                .OrderBy(c => c.DistanceAlongM)
                .ToArray();
        }

        var cost = new double[n][];
        var back = new int[n][];
        cost[0] = candidates[0].Select(c => c.OffsetM).ToArray();
        back[0] = new int[candidates[0].Length];

        for (var i = 1; i < n; i++)
        {
            var cur = candidates[i];
            var prev = candidates[i - 1];
            cost[i] = new double[cur.Length];
            back[i] = new int[cur.Length];
            for (var c = 0; c < cur.Length; c++)
            {
                var bestCost = double.PositiveInfinity;
                var bestPrev = -1;
                for (var p = 0; p < prev.Length; p++)
                {
                    if (prev[p].DistanceAlongM > cur[c].DistanceAlongM + 1e-6) break; // sorted by distance
                    if (cost[i - 1][p] < bestCost)
                    {
                        bestCost = cost[i - 1][p];
                        bestPrev = p;
                    }
                }
                cost[i][c] = bestPrev < 0 ? double.PositiveInfinity : bestCost + cur[c].OffsetM;
                back[i][c] = bestPrev;
            }
        }

        // Cheapest end; ties go to the earliest position
        var last = -1;
        for (var c = 0; c < cost[n - 1].Length; c++)
        {
            if (double.IsFinite(cost[n - 1][c]) && (last < 0 || cost[n - 1][c] < cost[n - 1][last]))
                last = c;
        }
        if (last < 0) return null;

        var dist = new double[n];
        var offset = new double[n];
        for (int i = n - 1, c = last; i >= 0; c = back[i][c], i--)
        {
            dist[i] = candidates[i][c].DistanceAlongM;
            offset[i] = candidates[i][c].OffsetM;
        }
        // Equal distances within the tolerance above: make them exactly non-decreasing
        for (var i = 1; i < n; i++)
            dist[i] = Math.Max(dist[i], dist[i - 1]);
        return (dist, offset);
    }
}
