using Tursib.Transit.Headways;
using Tursib.Transit.Network;

namespace TursibBackend.Services.Twin;

/// <summary>
/// Glue between the twin's <see cref="VehicleTwin"/>s and the pure headway library: places each
/// matched, fresh vehicle on its route's canonical pattern, builds its trajectory (in canonical
/// distance) from the twin's ring, and runs <see cref="HeadwayCalculator"/>. Shared by the
/// bunching loop in <see cref="TwinService"/> and the REST endpoint, so both see the same numbers.
/// </summary>
public static class HeadwayEvaluator
{
    public static IReadOnlyList<HeadwaySample> Compute(IEnumerable<VehicleTwin> twins, TransitNetwork net, long now, int maxAgeSec)
    {
        var progress = new List<VehicleProgress>();
        var trajectories = new Dictionary<string, ITrajectory>(StringComparer.Ordinal);

        foreach (var twin in twins)
        {
            if (twin.Match is not { } match) continue;                    // unmatched: no trip, no position on the line
            if (now - twin.UnixTime > maxAgeSec) continue;                // stopped reporting
            if (twin.ServiceDate is { } date && date != net.ServiceDate) continue; // matched on another day
            var map = CanonicalMapper.MapFor(match, net);
            if (map is null) continue;                                    // pattern has no stop in common with the canonical one

            progress.Add(new VehicleProgress(twin.VehicleId, match, map.ToCanonical(match.DistanceAlongM)));

            // The ring holds distances along the matched pattern; the current point extends it to "now".
            var points = twin.Trajectory
                .Select(s => ((double)s.UnixTime, map.ToCanonical(s.DistanceAlongM)))
                .ToList();
            points.Add(((double)twin.UnixTime, map.ToCanonical(match.DistanceAlongM)));
            trajectories[twin.VehicleId] = new PolylineTrajectory(points);
        }

        return HeadwayCalculator.Compute(progress, id => trajectories.GetValueOrDefault(id), net, now);
    }
}
