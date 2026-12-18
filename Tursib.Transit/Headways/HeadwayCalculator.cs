using Tursib.Transit.Network;

namespace Tursib.Transit.Headways;

/// <summary>
/// Headways between consecutive vehicles of the same (route, direction). Pure.
/// <para>
/// Vehicles are ordered by <see cref="VehicleProgress.CanonicalDistM"/>; each vehicle forms a pair
/// with the one just ahead of it (the leader). Only vehicles strictly between the first and the
/// last stop of the canonical pattern count as in service: one still waiting at the origin
/// terminal (layover) or already at the destination is not paired, so two buses parked at a
/// terminal are not reported as bunched.
/// </para>
/// </summary>
public static class HeadwayCalculator
{
    /// <summary>A vehicle closer than this to the first/last canonical stop is not "in service" yet/anymore.</summary>
    public const double TerminalMarginM = 20;

    public static IReadOnlyList<HeadwaySample> Compute(
        IReadOnlyList<VehicleProgress> vehicles,
        Func<string, ITrajectory?> trajectoryOf,
        TransitNetwork net,
        long now)
    {
        ArgumentNullException.ThrowIfNull(vehicles);
        ArgumentNullException.ThrowIfNull(trajectoryOf);
        ArgumentNullException.ThrowIfNull(net);

        var samples = new List<HeadwaySample>();
        var groups = vehicles
            .GroupBy(v => (v.Match.RouteId, v.Match.DirectionId))
            .OrderBy(g => g.Key.RouteId).ThenBy(g => g.Key.DirectionId);

        foreach (var group in groups)
        {
            var canonical = net.CanonicalPattern(group.Key.RouteId, group.Key.DirectionId);
            if (canonical is null || canonical.StopCount < 2) continue;
            var first = canonical.StopDistM[0] + TerminalMarginM;
            var last = canonical.StopDistM[^1] - TerminalMarginM;

            var ordered = group
                .Where(v => v.CanonicalDistM > first && v.CanonicalDistM < last)
                .OrderByDescending(v => v.CanonicalDistM)
                .ThenBy(v => v.VehicleId, StringComparer.Ordinal)
                .ToList();

            for (var i = 0; i + 1 < ordered.Count; i++)
                samples.Add(Pair(ordered[i], ordered[i + 1], trajectoryOf, net, now));
        }
        return samples;
    }

    private static HeadwaySample Pair(VehicleProgress leader, VehicleProgress follower,
        Func<string, ITrajectory?> trajectoryOf, TransitNetwork net, long now)
    {
        var distance = leader.CanonicalDistM - follower.CanonicalDistM;

        double? timeHeadway = null;
        if (trajectoryOf(leader.VehicleId)?.TimeAtDistance(follower.CanonicalDistM) is double at)
        {
            var h = now - at;
            if (h >= 0) timeHeadway = h;
        }

        var scheduled = ScheduledHeadway(leader, follower, net);
        double? ratio = timeHeadway is double th && scheduled >= 1 ? th / scheduled : null;

        return new HeadwaySample(
            follower.Match.RouteId, follower.Match.DirectionId,
            leader.VehicleId, follower.VehicleId,
            leader.Match.TripId, follower.Match.TripId,
            distance, timeHeadway, scheduled, ratio, now);
    }

    /// <summary>
    /// Planned gap: how much later than the leader the follower's trip is scheduled to pass the
    /// follower's current canonical distance. Falls back to the difference of the trips' start
    /// times when the schedule at that point cannot be evaluated.
    /// </summary>
    private static double ScheduledHeadway(VehicleProgress leader, VehicleProgress follower, TransitNetwork net)
    {
        if (!net.Trips.TryGetValue(leader.Match.TripId, out var leaderTrip) ||
            !net.Trips.TryGetValue(follower.Match.TripId, out var followerTrip))
            return 0;

        var leaderMap = CanonicalMapper.MapFor(leader.Match, net);
        var followerMap = CanonicalMapper.MapFor(follower.Match, net);
        if (leaderMap is null || followerMap is null ||
            !net.Patterns.TryGetValue(leaderTrip.PatternId, out var leaderPattern) ||
            !net.Patterns.TryGetValue(followerTrip.PatternId, out var followerPattern))
            return followerTrip.StartSec - leaderTrip.StartSec;

        var c = follower.CanonicalDistM;
        var atLeader = leaderTrip.ScheduledSecAt(leaderPattern, leaderMap.ToOwn(c));
        var atFollower = followerTrip.ScheduledSecAt(followerPattern, followerMap.ToOwn(c));
        return atFollower - atLeader;
    }
}
