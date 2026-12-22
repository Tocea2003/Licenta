using Tursib.Transit.Control;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Experiments;

/// <summary>
/// Runs the same scenario under several holding policies over many seeds and summarises the
/// metrics. Every (policy, seed) run is an in-process <see cref="SimulationEngine"/> run; for a
/// given seed all policies see identical random draws (common random numbers, see
/// <see cref="SimRandom"/>), so differences between policies are paired and much less noisy
/// than independent replications.
/// </summary>
public static class ExperimentRunner
{
    /// <summary>How long after the scenario window the clock keeps running so trips that start in it can finish.</summary>
    public const int FinishMarginSec = 4 * 3600;

    /// <summary>
    /// Runs <paramref name="seeds"/> replications (seeds <c>baseOpt.Seed</c> .. <c>baseOpt.Seed + seeds - 1</c>)
    /// of <paramref name="sc"/> for every policy. The first policy is the baseline the paired
    /// differences refer to (normally <see cref="NoControlPolicy"/>). Holds are only applied at
    /// <paramref name="controlStops"/> (default: <see cref="DefaultControlStopSelector"/>).
    /// </summary>
    public static IReadOnlyList<PolicySummary> Run(
        TransitNetwork net,
        SimulationScenario sc,
        SimulationOptions baseOpt,
        IReadOnlyList<IHoldingPolicy> policies,
        int seeds,
        IControlStopSelector? controlStops = null)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(sc);
        ArgumentNullException.ThrowIfNull(baseOpt);
        ArgumentNullException.ThrowIfNull(policies);
        if (policies.Count == 0) throw new ArgumentException("At least one policy is required.", nameof(policies));
        if (seeds < 1) throw new ArgumentOutOfRangeException(nameof(seeds));

        controlStops ??= new DefaultControlStopSelector(net);
        var runScenario = sc with { HorizonSec = sc.HorizonSec ?? sc.EndSec + FinishMarginSec };
        var schedule = ScheduleReference.From(net, sc);

        var perPolicy = policies.Select(_ => new List<ExperimentMetrics>(seeds)).ToArray();
        for (var k = 0; k < seeds; k++)
        {
            var opt = baseOpt with { Seed = baseOpt.Seed + k };
            for (var p = 0; p < policies.Count; p++)
            {
                var result = new SimulationEngine(net, runScenario, opt, policies[p], controlStops)
                    .RunToEnd(recordTrajectories: false);
                perPolicy[p].Add(MetricsCalculator.Compute(policies[p].Name, opt.Seed, result.StopEvents, schedule));
            }
        }

        var summaries = new List<PolicySummary>(policies.Count);
        for (var p = 0; p < policies.Count; p++)
        {
            var runs = perPolicy[p];
            PairedDifference? paired = null;
            if (p > 0)
            {
                var baseline = perPolicy[0];
                MeanCi Diff(Func<ExperimentMetrics, double> f) =>
                    MeanCi.FromSamples(runs.Select((m, i) => f(m) - f(baseline[i])).ToList());
                paired = new PairedDifference(policies[0].Name,
                    Diff(m => m.HeadwayCv), Diff(m => m.MeanWaitSec), Diff(m => m.ExcessWaitSec),
                    Diff(m => m.BunchingEpisodes), Diff(m => m.MeanHoldSec), Diff(m => m.MeanTripTimeSec),
                    Diff(m => m.HeadwayDeviation));
            }

            MeanCi Ci(Func<ExperimentMetrics, double> f) => MeanCi.FromSamples(runs.Select(f).ToList());
            summaries.Add(new PolicySummary(policies[p].Name, seeds,
                Ci(m => m.HeadwayCv), Ci(m => m.MeanWaitSec), Ci(m => m.ExcessWaitSec),
                Ci(m => m.BunchingEpisodes), Ci(m => m.MeanHoldSec), Ci(m => m.MeanTripTimeSec),
                Ci(m => m.HeadwayDeviation),
                runs, paired));
        }
        return summaries;
    }

    /// <summary>
    /// Why each perturbation of <paramref name="sc"/> that would have no effect has none (unknown
    /// trip, trip outside the route/direction/window, stop the delay cannot apply to). The engine
    /// skips those silently, which would report an unperturbed run as a perturbed one.
    /// </summary>
    public static IReadOnlyList<string> IneffectivePerturbations(TransitNetwork net, SimulationScenario sc)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(sc);

        var problems = new List<string>();
        foreach (var p in sc.Perturbations)
        {
            var (tripId, shift) = p switch
            {
                DelayInjection d => (d.TripId, 0),
                CancelTrip c => (c.TripId, 0),
                ExtraTrip e => (e.TemplateTripId, e.ShiftSec),
                _ => throw new ArgumentException($"Unknown perturbation {p}.", nameof(sc)),
            };
            if (!net.Trips.TryGetValue(tripId, out var trip))
                problems.Add($"trip '{tripId}' is not in the network");
            else if (!sc.RouteIds.Contains(trip.RouteId)
                     || (sc.DirectionId is int dir && trip.DirectionId != dir)
                     || trip.StartSec + shift < sc.StartSec || trip.StartSec + shift > sc.EndSec)
                problems.Add($"trip '{tripId}' is outside the simulated route, direction or time window");
            else if (p is DelayInjection delay && (delay.StopIndex < 0 || delay.StopIndex >= trip.DepSec.Length - 1))
                problems.Add($"trip '{tripId}' does not depart from stop index {delay.StopIndex} (0..{trip.DepSec.Length - 2})");
        }
        return problems;
    }
}
