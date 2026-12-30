using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Geometry;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.WhatIf;

/// <summary>What to compare: one line and direction, trips starting in a window, and the changes.</summary>
public sealed record WhatIfRequest(int RouteId, int DirectionId, int FromSec, int ToSec, IReadOnlyList<ServiceChange> Changes);

/// <summary>One side of the comparison (mean over seeds, 95% CI).</summary>
/// <param name="MeanWaitSec">Waiting of a passenger who arrives at random, at the stops served in both cases.</param>
/// <param name="PeakBuses">Most buses on the road at once in this direction, by the timetable.</param>
/// <param name="VehicleKm">Kilometres along the line; the length of a detour is not known, so it is not in it.</param>
public sealed record WhatIfOutcome(int Trips, int PeakBuses, double VehicleKm, MeanCi MeanWaitSec, MeanCi TripTimeSec, MeanCi HeadwayCv, MeanCi BunchingEpisodes);

/// <summary>A stop nobody serves any more.</summary>
/// <param name="PassengersPerHour">Passengers per hour the model expects there.</param>
/// <param name="WalkM">Straight-line distance to the nearest stop of the line that stays open.</param>
public sealed record ClosedStopImpact(int StopId, string Name, double PassengersPerHour, double WalkM);

/// <summary>Today's service against the changed one; the deltas are changed minus today.</summary>
public sealed record WhatIfResult(
    int Seeds, WhatIfOutcome Today, WhatIfOutcome Changed,
    MeanCi DeltaWaitSec, MeanCi DeltaTripTimeSec, MeanCi DeltaHeadwayCv, MeanCi DeltaBunchingEpisodes,
    IReadOnlyList<ClosedStopImpact> ClosedStops);

/// <summary>Simulates a service change against today's timetable, without holding, on the same seeds.</summary>
public static class WhatIfRunner
{
    public static WhatIfResult Run(TransitNetwork net, WhatIfRequest request, SimulationOptions options, int seeds = 30)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        if (seeds < 2) throw new ArgumentOutOfRangeException(nameof(seeds));
        if (request.Changes is not { Count: > 0 }) throw new ArgumentException("No change was given.", nameof(request));
        if (request.ToSec <= request.FromSec) throw new ArgumentException("The window ends before it starts.", nameof(request));

        var (route, dir, from, to) = (request.RouteId, request.DirectionId, request.FromSec, request.ToSec);
        var today = WhatIfPlanner.Apply(net, route, dir, from, to, []);
        var changed = WhatIfPlanner.Apply(net, route, dir, from, to, request.Changes);
        foreach (var n in new[] { today, changed })
            if (InWindow(n, request).Count() < 3) throw new ArgumentException("Fewer than three trips start in this window.", nameof(request));

        IReadOnlyList<int> closed = request.Changes.OfType<CloseStreet>().FirstOrDefault() is { } c
            ? WhatIfPlanner.ClosedStops(net.CanonicalPattern(route, dir)!, c) : [];

        var a = Simulate(today, request, options, seeds, closed);
        var b = Simulate(changed, request, options, seeds, closed);
        MeanCi Delta(Func<ExperimentMetrics, double> f) => MeanCi.FromSamples(b.Select((m, i) => f(m) - f(a[i])).ToList());

        return new WhatIfResult(seeds, Outcome(today, request, a), Outcome(changed, request, b),
            Delta(m => m.MeanWaitSec), Delta(m => m.MeanTripTimeSec), Delta(m => m.HeadwayCv), Delta(m => m.BunchingEpisodes),
            closed.Select(id => Impact(net, route, dir, id, closed, options)).ToList());
    }

    private static IEnumerable<ScheduledTrip> InWindow(TransitNetwork net, WhatIfRequest r) =>
        net.TripsFor(r.RouteId, r.DirectionId).Where(t => t.StartSec >= r.FromSec && t.StartSec <= r.ToSec);

    private static ExperimentMetrics[] Simulate(TransitNetwork net, WhatIfRequest r, SimulationOptions options, int seeds, IReadOnlyList<int> closed)
    {
        var scenario = new SimulationScenario([r.RouteId], r.DirectionId, r.FromSec, r.ToSec, [], r.ToSec + ExperimentRunner.FinishMarginSec);
        var schedule = ScheduleReference.From(net, scenario);
        var result = new ExperimentMetrics[seeds];
        for (var k = 0; k < seeds; k++)
        {
            var events = new SimulationEngine(net, scenario, options with { Seed = options.Seed + k }).RunToEnd(recordTrajectories: false).StopEvents;
            var all = MetricsCalculator.Compute(NoControlPolicy.Instance.Name, options.Seed + k, events, schedule);
            // Waiting is compared at the same stops, so a closure cannot look good by dropping bad ones.
            result[k] = closed.Count == 0 ? all : all with
            {
                MeanWaitSec = MetricsCalculator.Compute(all.Policy, all.Seed, events.Where(e => !closed.Contains(e.StopId)).ToList(), schedule).MeanWaitSec,
            };
        }
        return result;
    }

    private static WhatIfOutcome Outcome(TransitNetwork net, WhatIfRequest r, ExperimentMetrics[] runs)
    {
        var trips = InWindow(net, r).ToList();
        MeanCi Ci(Func<ExperimentMetrics, double> f) => MeanCi.FromSamples(runs.Select(f).ToList());
        return new WhatIfOutcome(trips.Count,
            trips.Max(t => trips.Count(o => o.StartSec <= t.StartSec && o.EndSec > t.StartSec)),
            trips.Sum(t => net.PatternOf(t).ServedLengthM) / 1000,
            Ci(m => m.MeanWaitSec), Ci(m => m.MeanTripTimeSec), Ci(m => m.HeadwayCv), Ci(m => m.BunchingEpisodes));
    }

    private static ClosedStopImpact Impact(TransitNetwork net, int route, int dir, int stopId, IReadOnlyList<int> closed, SimulationOptions options)
    {
        var stop = net.Stops[stopId];
        var walk = net.CanonicalPattern(route, dir)!.StopIds.Where(id => !closed.Contains(id))
            .Min(id => Geodesy.HaversineM(stop.Position, net.Stops[id].Position));
        return new ClosedStopImpact(stopId, stop.Name, options.PaxPerMinPerStop * options.DemandMultiplier * 60, walk);
    }
}
