using Tursib.Transit.Geometry;

namespace Tursib.Transit.Network;

/// <summary>A stop (GTFS stop_id = Station.Id in the backend).</summary>
public sealed record StopInfo(int StopId, string Name, GeoPoint Position);

/// <summary>
/// A distinct stopping pattern: one shape and one ordered list of stops. Trips that share
/// shape and stop sequence share the pattern, so stop distances are projected once.
/// </summary>
/// <param name="StopDistM">Distance of each stop along the shape, metres, non-decreasing.</param>
public sealed record TripPattern(string PatternId, int RouteId, int DirectionId, string ShapeId, int[] StopIds, double[] StopDistM)
{
    public int StopCount => StopIds.Length;

    /// <summary>Distance between the first and the last stop along the shape.</summary>
    public double ServedLengthM => StopDistM.Length == 0 ? 0 : StopDistM[^1] - StopDistM[0];
}

/// <summary>
/// One real trip of the service day, with times in seconds since the start of the service
/// day (may pass 86 400). Arrays are parallel to the pattern's stops and non-decreasing.
/// </summary>
public sealed record ScheduledTrip(string TripId, int RouteId, int DirectionId, string ServiceId, string PatternId, int[] ArrSec, int[] DepSec)
{
    public int StartSec => DepSec[0];

    public int EndSec => ArrSec[^1];

    /// <summary>
    /// Scheduled time at <paramref name="distM"/> along the pattern's shape: linear between
    /// the departure from one stop and the arrival at the next, by distance. Before the first
    /// stop this is <see cref="StartSec"/>, after the last <see cref="EndSec"/>. Exactly at a
    /// stop it is the departure time from that stop.
    /// </summary>
    public double ScheduledSecAt(TripPattern p, double distM)
    {
        ArgumentNullException.ThrowIfNull(p);
        var dist = p.StopDistM;
        if (dist.Length != DepSec.Length)
            throw new ArgumentException($"Pattern {p.PatternId} does not match trip {TripId}.", nameof(p));

        if (double.IsNaN(distM) || distM <= dist[0]) return StartSec;
        if (distM >= dist[^1]) return EndSec;

        // Last stop at or before distM (stops may share a distance)
        var lo = 0;
        var hi = dist.Length - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (dist[mid] <= distM) lo = mid; else hi = mid - 1;
        }

        var i = lo;
        var segLen = dist[i + 1] - dist[i];
        if (segLen <= 0) return DepSec[i];
        var t = (distM - dist[i]) / segLen;
        return DepSec[i] + t * (ArrSec[i + 1] - DepSec[i]);
    }
}
