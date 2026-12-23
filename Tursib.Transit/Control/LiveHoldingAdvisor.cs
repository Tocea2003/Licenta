using Tursib.Transit.Headways;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;

namespace Tursib.Transit.Control;

/// <summary>Tuning of the live holding decision.</summary>
/// <param name="DecisionDistanceM">A vehicle is decided on once it is this close before a control stop (time for the command to arrive).</param>
/// <param name="AtStopToleranceM">A vehicle this far past the stop along the shape still counts as being at it (GPS noise).</param>
/// <param name="MinHoldSec">Shorter holds are not worth a command.</param>
public sealed record LiveHoldingOptions(double DecisionDistanceM = 200, double AtStopToleranceM = 30, int MinHoldSec = 5);

/// <summary>
/// One decision for one visit of a vehicle to a control stop. <see cref="HoldSec"/> 0 means
/// "no hold": the caller still remembers it, so the visit is decided only once.
/// </summary>
public sealed record HoldDecision(
    string VehicleId,
    string TripId,
    int RouteId,
    int DirectionId,
    int StopId,
    string StopName,
    int StopIndex,
    int HoldSec,
    double ForwardHeadwaySec,
    double ScheduledHeadwaySec);

/// <summary>
/// The live counterpart of the hold decision inside <see cref="Simulation.SimulationEngine"/>
/// (stage 4C, ADR-013): the same policies and control stops, fed with the matched vehicles and
/// the headways the twin computes. Pure; what was already decided comes from the caller.
/// </summary>
public static class LiveHoldingAdvisor
{
    /// <param name="net">The network of the service day.</param>
    /// <param name="matches">Fresh matched vehicles.</param>
    /// <param name="headways">Headways of the same vehicles (<see cref="HeadwayCalculator"/>).</param>
    /// <param name="policy">Holding policy.</param>
    /// <param name="controlStops">Where it may act; null = every stop.</param>
    /// <param name="options">Decision window and minimum hold.</param>
    /// <param name="serviceSec">Now, seconds since the start of the service day.</param>
    /// <param name="isDecided">Whether (vehicle, trip, stop) was already decided.</param>
    /// <param name="advisedHoldSec">Hold already advised to (vehicle, trip, stop); 0 when none.</param>
    public static IReadOnlyList<HoldDecision> Decide(
        TransitNetwork net,
        IEnumerable<TripMatch> matches,
        IReadOnlyList<HeadwaySample> headways,
        IHoldingPolicy policy,
        IControlStopSelector? controlStops,
        LiveHoldingOptions options,
        int serviceSec,
        Func<string, string, int, bool> isDecided,
        Func<string, string, int, double> advisedHoldSec)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(headways);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(isDecided);
        ArgumentNullException.ThrowIfNull(advisedHoldSec);

        var ahead = headways.ToDictionary(h => h.FollowerVehicleId, StringComparer.Ordinal);
        var behind = headways.ToDictionary(h => h.LeaderVehicleId, StringComparer.Ordinal);
        var result = new List<HoldDecision>();

        foreach (var match in matches.OrderBy(m => m.VehicleId, StringComparer.Ordinal))
        {
            // No leader, or its headway not observed yet: nothing to decide on (try again later).
            if (!ahead.TryGetValue(match.VehicleId, out var sample)) continue;
            if (sample.TimeHeadwaySec is not double observed || sample.ScheduledHeadwaySec < 1) continue;
            if (!net.Patterns.TryGetValue(match.PatternId, out var pattern)) continue;

            var index = ApproachedControlStop(pattern, match, controlStops, options);
            if (index < 0) continue;
            var stopId = pattern.StopIds[index];
            if (isDecided(match.VehicleId, match.TripId, stopId)) continue;

            // The observed headway runs from the moment the leader reached this point, so a hold it
            // was given at this stop is still inside it. The engine counts from the leader's departure.
            var forward = Math.Max(0, observed - advisedHoldSec(sample.LeaderVehicleId, sample.LeaderTripId, stopId));
            var backward = behind.TryGetValue(match.VehicleId, out var follower) ? follower.TimeHeadwaySec : null;

            var hold = policy.HoldSeconds(new HoldingContext(
                match.VehicleId, match.TripId, match.RouteId, match.DirectionId, index, stopId,
                serviceSec, forward, forward, backward, sample.ScheduledHeadwaySec, match.DelaySec));
            var seconds = hold >= options.MinHoldSec ? (int)Math.Round(hold) : 0;

            result.Add(new HoldDecision(
                match.VehicleId, match.TripId, match.RouteId, match.DirectionId, stopId,
                net.Stops.TryGetValue(stopId, out var stop) ? stop.Name : string.Empty,
                index, seconds, forward, sample.ScheduledHeadwaySec));
        }
        return result;
    }

    /// <summary>Index of the control stop the vehicle is at or about to reach; -1 when none.</summary>
    private static int ApproachedControlStop(
        TripPattern pattern, TripMatch match, IControlStopSelector? controlStops, LiveHoldingOptions options)
    {
        // Nothing departs from the terminus. The first stop is skipped too: live, a vehicle is only
        // paired with a leader once it has left it (HeadwayCalculator.TerminalMarginM), so a hold
        // there would always come too late. Terminal holding stays an offline-experiment feature.
        for (var i = 1; i < pattern.StopCount - 1; i++)
        {
            var toStop = pattern.StopDistM[i] - match.DistanceAlongM;
            if (toStop < -options.AtStopToleranceM) continue;
            if (toStop > options.DecisionDistanceM) break;
            if (controlStops is null || controlStops.IsControlStop(match.RouteId, match.DirectionId, i, pattern.StopIds[i]))
                return i;
        }
        return -1;
    }
}
