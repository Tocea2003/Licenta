using Tursib.Transit.Geometry;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Validation;

/// <summary>Simulated positions sampled like a recording, with the simulator's own stop events.</summary>
public sealed record SimulatedFeed(IReadOnlyList<PositionReport> Reports, IReadOnlyList<StopEvent> StopEvents)
{
    /// <summary>
    /// Simulates the given routes and reads every vehicle at the recording's own answer times, each
    /// position 1–3 s old. Vehicle ids are the pooled ones the simulator publishes.
    /// </summary>
    /// <param name="snapshotsSec">Service-day seconds of the answers, ascending.</param>
    /// <param name="midnightUnix">Unix time of service-day second 0.</param>
    /// <param name="noiseM">Standard deviation of Gaussian noise added to each coordinate axis, metres.</param>
    public static SimulatedFeed Generate(TransitNetwork net, IReadOnlyList<int> routeIds, IReadOnlyList<int> snapshotsSec,
        long midnightUnix, SimulationOptions options, double noiseM = 0)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(routeIds);
        ArgumentNullException.ThrowIfNull(snapshotsSec);
        if (snapshotsSec.Count == 0) return new SimulatedFeed([], []);

        // Start early enough that every trip on the road at the first answer has been dispatched.
        var longest = routeIds.SelectMany(r => net.TripsFor(r)).Select(t => t.EndSec - t.StartSec).DefaultIfEmpty(0).Max();
        var start = Math.Max(0, snapshotsSec[0] - longest - 1800);
        var run = new SimulationEngine(net, new SimulationScenario(routeIds, null, start, snapshotsSec[^1], []),
            options with { TickSec = 1 }).RunToEnd();
        var vehicleOf = run.StopEvents.GroupBy(e => e.TripId).ToDictionary(g => g.Key, g => g.First().VehicleId, StringComparer.Ordinal);

        var reports = new List<PositionReport>();
        foreach (var (tripId, samples) in run.Trajectories.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            // A bus still waiting (late) at its first stop when the run ends has no departure yet.
            if (!vehicleOf.TryGetValue(tripId, out var vehicleId)) continue;
            var trip = net.Trips[tripId];
            var pattern = net.PatternOf(trip);
            var shape = net.ShapeOf(pattern);
            var cursor = 0;
            var lastSec = -1;
            foreach (var snapshot in snapshotsSec)
            {
                var rng = SimRandom.For(options.Seed, tripId, snapshot, "report");
                var sec = snapshot - 1 - (int)(rng.NextDouble() * 3);
                if (sec <= lastSec || sec < samples[0].TSec) continue;
                while (cursor + 1 < samples.Length && samples[cursor + 1].TSec <= sec) cursor++;
                if (sec > samples[cursor].TSec + 1) break; // the trip has ended
                lastSec = sec;

                var dist = samples[cursor].DistM;
                var position = shape.PointAt(dist);
                if (noiseM > 0)
                    position = Geodesy.FromLocal(position, new LocalPoint(noiseM * rng.NextNormal(), noiseM * rng.NextNormal()));
                var next = Array.FindIndex(pattern.StopDistM, d => d >= dist - 1e-6);
                reports.Add(new PositionReport(midnightUnix + sec, vehicleId, trip.RouteId, position,
                    net.Stops[pattern.StopIds[next < 0 ? pattern.StopCount - 1 : next]].Name, tripId));
            }
        }
        return new SimulatedFeed(reports, run.StopEvents);
    }
}
