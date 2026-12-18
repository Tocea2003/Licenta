using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Tests;

/// <summary>
/// End-to-end accuracy of the trip matcher against the simulator's ground truth: run a
/// multi-trip, multi-route day through <see cref="SimulationEngine"/>, turn the known
/// trajectories into noisy live observations with the declared trip id dropped, feed the whole
/// fleet through one <see cref="TripMatcher"/>, and measure how often it infers the right trip
/// and how close its delay estimate is. The GPS noise is seeded, so the numbers are stable.
/// </summary>
public class MatcherAccuracyTests
{
    private static readonly GeoPoint Origin = new(45.7972, 24.1521);
    private static readonly DateOnly Day = new(2026, 12, 16);
    private static readonly HashSet<string> Weekday = ["WEEKDAY"];

    private const double GpsNoiseM = 10;   // standard deviation of the Gaussian GPS error
    private const int NoiseSeed = 20261216;
    private const int SampleStrideSec = 5; // one observation every 5 s
    private const int WarmupSec = 60;      // ignore the first minute of each trip

    private static GeoPoint At(double eastM, double northM) => Geodesy.FromLocal(Origin, new LocalPoint(eastM, northM));

    /// <summary>
    /// Two routes: a 12-stop street running north and a 10-stop street running east, each with a
    /// bus roughly every 5 min across the window. Enough simultaneous trips per route that the
    /// matcher has to use the schedule to tell successive buses apart.
    /// </summary>
    private static TransitNetwork BuildNetwork(int startSec, int endSec)
    {
        var trips = new List<GtfsTripRow>();
        var stopTimes = new List<GtfsStopTimeRow>();
        var shapePoints = new List<GtfsShapePointRow>();
        var stops = new List<StopInfo>();

        void Shape(string id, params GeoPoint[] pts)
        {
            for (var i = 0; i < pts.Length; i++)
                shapePoints.Add(new GtfsShapePointRow(id, i + 1, pts[i].Lat, pts[i].Lon));
        }

        void AddTrip(string id, int routeId, string shapeId, int start, int[] stopIds, int runSec)
        {
            trips.Add(new GtfsTripRow(id, routeId, 0, "WEEKDAY", shapeId));
            for (var i = 0; i < stopIds.Length; i++)
            {
                var t = GtfsTime.Format(start + i * runSec);
                stopTimes.Add(new GtfsStopTimeRow(id, (i + 1) * 10, stopIds[i], t, t));
            }
        }

        // Route 1: north, 12 stops 400 m apart.
        var r1Stops = new int[12];
        for (var i = 0; i < 12; i++) { r1Stops[i] = 100 + i; stops.Add(new StopInfo(100 + i, $"N{i}", At(0, i * 400))); }
        Shape("S1", At(0, -20), At(0, 12 * 400));

        // Route 2: east, 10 stops 350 m apart.
        var r2Stops = new int[10];
        for (var i = 0; i < 10; i++) { r2Stops[i] = 200 + i; stops.Add(new StopInfo(200 + i, $"E{i}", At(i * 350, 0))); }
        Shape("S2", At(-20, 0), At(10 * 350, 0));

        var n = 0;
        for (var s = startSec; s + 11 * 60 <= endSec; s += 300) AddTrip($"R1-{n++}", 1, "S1", s, r1Stops, 60);
        n = 0;
        for (var s = startSec + 140; s + 9 * 70 <= endSec; s += 360) AddTrip($"R2-{n++}", 2, "S2", s, r2Stops, 70);

        return TransitNetworkBuilder.Build(new GtfsSnapshot(trips, stopTimes, shapePoints, stops), Day, Weekday);
    }

    [Fact]
    public void InfersTheRightTrip_AndTheDelay_FromNoisyPositions()
    {
        const int startSec = 0;
        const int endSec = 150 * 60; // 2.5 h

        var net = BuildNetwork(startSec, endSec);
        var scenario = new SimulationScenario(net.RouteIds.ToList(), DirectionId: null, startSec, endSec, []);
        var truth = new SimulationEngine(net, scenario, new SimulationOptions(Seed: 7, TickSec: 1)).RunToEnd();

        // Turn trajectories into noisy, declared-id-free observations, then order the whole fleet by time.
        var observations = new List<(int ServiceSec, VehicleObservation Obs, string TrueTripId, double KnownDelay, bool Warm)>();
        foreach (var (tripId, samples) in truth.Trajectories)
        {
            var trip = net.Trips[tripId];
            var pattern = net.PatternOf(trip);
            var shape = net.ShapeOf(pattern);
            var firstT = samples[0].TSec;

            TrajectorySample? prev = null;
            foreach (var sample in samples)
            {
                var sec = (int)Math.Round(sample.TSec);
                if (sec % SampleStrideSec != 0) { prev = sample; continue; }

                var truePos = shape.PointAt(sample.DistM);
                var heading = shape.BearingAt(sample.DistM);
                var speedKmh = prev is { } p && sample.TSec > p.TSec
                    ? (sample.DistM - p.DistM) / (sample.TSec - p.TSec) * 3.6
                    : 0;

                var rng = SimRandom.For(NoiseSeed, tripId, sec, "gps");
                var noisy = Geodesy.FromLocal(truePos, new LocalPoint(GpsNoiseM * rng.NextNormal(), GpsNoiseM * rng.NextNormal()));

                var obs = new VehicleObservation($"veh:{tripId}", trip.RouteId, trip.DirectionId, DeclaredTripId: null,
                    noisy, heading, Math.Max(0, speedKmh), sec);

                double knownDelay = sample.DistM <= pattern.StopDistM[0] + 1e-6
                    ? Math.Max(0, sec - trip.DepSec[0])
                    : sec - trip.ScheduledSecAt(pattern, sample.DistM);

                observations.Add((sec, obs, tripId, knownDelay, sample.TSec >= firstT + WarmupSec));
                prev = sample;
            }
        }

        observations.Sort((a, b) =>
        {
            var c = a.ServiceSec.CompareTo(b.ServiceSec);
            return c != 0 ? c : string.CompareOrdinal(a.Obs.VehicleId, b.Obs.VehicleId);
        });

        var matcher = new TripMatcher(new MatcherOptions());
        int warm = 0, correct = 0, matched = 0;
        double absDelaySum = 0;
        foreach (var (serviceSec, obs, trueTripId, knownDelay, isWarm) in observations)
        {
            var match = matcher.Update(obs, net, serviceSec);
            if (!isWarm) continue;
            warm++;
            if (match is null) continue;
            matched++;
            if (match.TripId == trueTripId)
            {
                correct++;
                absDelaySum += Math.Abs(match.DelaySec - knownDelay);
            }
        }

        var accuracy = (double)correct / warm;
        var delayMae = correct > 0 ? absDelaySum / correct : double.NaN;

        // Thresholds documented in ADR-007; measured values are well inside them.
        Assert.True(warm > 2000, $"expected a large sample, got {warm} warm observations");
        Assert.True(accuracy >= 0.95, $"trip accuracy {accuracy:P2} ({correct}/{warm}); matched {matched}");
        Assert.True(delayMae < 30, $"delay MAE {delayMae:F2}s over {correct} correct matches (accuracy {accuracy:P2})");
    }
}
