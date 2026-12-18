using Tursib.Transit.Matching;
using Tursib.Transit.Network;

namespace Tursib.Transit.Headways;

/// <summary>
/// Maps distances between a trip's own pattern and the canonical pattern of its route/direction.
/// A route can run several patterns (short turns, variants); vehicles on different patterns are
/// only comparable once they are placed on one common axis. The choice (ADR-009): anchor on the
/// stops the two patterns share, in order, and interpolate linearly by distance between anchors;
/// beyond the first/last anchor keep the constant offset of that anchor. Patterns that share no
/// stop cannot be mapped (the vehicle is left out of headway pairing).
/// </summary>
public sealed class PatternMap
{
    private readonly double[]? _own;    // anchors on the vehicle's own pattern (ascending); null = identity
    private readonly double[]? _canon;  // matching anchors on the canonical pattern (non-decreasing)

    private PatternMap(double[]? own, double[]? canon)
    {
        _own = own;
        _canon = canon;
    }

    public static PatternMap Identity { get; } = new(null, null);

    /// <summary>Builds the map; null when the patterns have no stop in common.</summary>
    public static PatternMap? Build(TripPattern own, TripPattern canonical)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(canonical);
        if (string.Equals(own.PatternId, canonical.PatternId, StringComparison.Ordinal))
            return Identity;

        var o = new List<double>();
        var c = new List<double>();
        var j = 0;
        for (var i = 0; i < own.StopCount; i++)
        {
            // Greedy forward search keeps the anchors in order even when a stop repeats (loops).
            for (var k = j; k < canonical.StopCount; k++)
            {
                if (canonical.StopIds[k] != own.StopIds[i]) continue;
                o.Add(own.StopDistM[i]);
                c.Add(canonical.StopDistM[k]);
                j = k + 1;
                break;
            }
        }
        return o.Count == 0 ? null : new PatternMap(o.ToArray(), c.ToArray());
    }

    public double ToCanonical(double ownDistM) => _own is null ? ownDistM : Interpolate(_own, _canon!, ownDistM);

    public double ToOwn(double canonicalDistM) => _own is null ? canonicalDistM : Interpolate(_canon!, _own, canonicalDistM);

    private static double Interpolate(double[] x, double[] y, double v)
    {
        var n = x.Length;
        if (v <= x[0]) return y[0] + (v - x[0]);
        if (v >= x[n - 1]) return y[n - 1] + (v - x[n - 1]);

        var lo = 0;
        var hi = n - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (x[mid] <= v) lo = mid; else hi = mid;
        }
        var span = x[hi] - x[lo];
        if (span <= 0) return y[lo];
        return y[lo] + (v - x[lo]) / span * (y[hi] - y[lo]);
    }
}

/// <summary>Places matched vehicles on the canonical pattern of their route/direction.</summary>
public static class CanonicalMapper
{
    /// <summary>The map from the match's own pattern to the canonical one; null when unavailable.</summary>
    public static PatternMap? MapFor(TripMatch match, TransitNetwork net)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(net);
        if (!net.Patterns.TryGetValue(match.PatternId, out var own)) return null;
        var canonical = net.CanonicalPattern(match.RouteId, match.DirectionId);
        return canonical is null ? null : PatternMap.Build(own, canonical);
    }

    /// <summary>The vehicle's progress on the canonical pattern, or null when it cannot be mapped.</summary>
    public static VehicleProgress? Progress(TripMatch match, TransitNetwork net)
    {
        var map = MapFor(match, net);
        return map is null ? null : new VehicleProgress(match.VehicleId, match, map.ToCanonical(match.DistanceAlongM));
    }
}
