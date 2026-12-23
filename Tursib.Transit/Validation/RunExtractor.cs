using Tursib.Transit.Network;

namespace Tursib.Transit.Validation;

/// <summary>A matched position inside a run.</summary>
public readonly record struct RunPoint(long UnixTime, int ServiceSec, double DistM, string TripId);

/// <summary>
/// An uninterrupted stretch of one vehicle along one pattern. The trip may be corrected by the
/// matcher on the way; the movement is still one run.
/// </summary>
public sealed record VehicleRun(string VehicleId, TripPattern Pattern, IReadOnlyList<RunPoint> Points)
{
    /// <summary>
    /// Service-day second at which the run first reached <paramref name="distM"/> and the trip held
    /// then; null when the run did not cover that distance.
    /// </summary>
    public (double Sec, string TripId)? Crossing(double distM)
    {
        if (Points.Count == 0 || distM < Points[0].DistM) return null;
        for (var i = 0; i + 1 < Points.Count; i++)
        {
            var (a, b) = (Points[i], Points[i + 1]);
            if (b.DistM < distM || a.DistM > distM) continue;
            var span = b.DistM - a.DistM;
            var t = span > 0 ? (distM - a.DistM) / span : 0;
            return (a.ServiceSec + t * (b.ServiceSec - a.ServiceSec), a.TripId);
        }
        return null;
    }

    /// <summary>Seconds spent slower than <paramref name="stationaryMps"/> with the vehicle between the two distances.</summary>
    public double StationarySec(double fromM, double toM, double stationaryMps)
    {
        double total = 0;
        for (var i = 0; i + 1 < Points.Count; i++)
        {
            var (a, b) = (Points[i], Points[i + 1]);
            var mid = (a.DistM + b.DistM) / 2;
            var dt = b.ServiceSec - a.ServiceSec;
            if (mid >= fromM && mid <= toM && Math.Abs(b.DistM - a.DistM) < stationaryMps * dt) total += dt;
        }
        return total;
    }
}

public static class RunExtractor
{
    /// <summary>Splits every vehicle's matched positions into runs: a new pattern, a jump back or a long gap starts a new one.</summary>
    public static IReadOnlyList<VehicleRun> Extract(ReplayResult replay, TransitNetwork net, ReplayOptions options)
    {
        ArgumentNullException.ThrowIfNull(replay);
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(options);

        var runs = new List<VehicleRun>();
        foreach (var vehicle in replay.Points.Where(p => p.Match is not null).GroupBy(p => p.Report.VehicleId))
        {
            List<RunPoint>? current = null;
            string? pattern = null;
            foreach (var p in vehicle)
            {
                var m = p.Match!;
                if (current is null || pattern != m.PatternId
                    || m.DistanceAlongM < current[^1].DistM - PositionReplay.NewRunBackwardM
                    || p.Report.UnixTime - current[^1].UnixTime > options.MaxSampleGapSec)
                {
                    current = [];
                    pattern = m.PatternId;
                    runs.Add(new VehicleRun(vehicle.Key, net.Patterns[pattern], current));
                }
                current.Add(new RunPoint(p.Report.UnixTime, p.ServiceSec, m.DistanceAlongM, m.TripId));
            }
        }
        return runs;
    }
}
