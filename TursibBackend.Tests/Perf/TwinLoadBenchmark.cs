using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Google.Protobuf;
using Tursib.Contracts;
using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Headways;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;
using TursibBackend.Services.Events;
using TursibBackend.Services.Twin;
using Xunit;
using TwinSample = TursibBackend.Services.Twin.TrajectorySample;

namespace TursibBackend.Tests.Perf;

/// <summary>
/// Load benchmark of the digital twin's in-process work (stage 5B, ADR-012): what one
/// <see cref="TwinService"/> tick computes for N vehicles, without Kafka, SignalR or a database.
/// Positions come from <see cref="SimulationEngine"/> on a synthetic multi-route network; stepping
/// the simulator is outside every stopwatch.
/// <code>
/// RUN_PERF=1 PERF_OUT=/tmp/perf PERF_RUN=1 dotnet test TursibBackend.Tests -c Release --filter "FullyQualifiedName~TwinLoadBenchmark"
/// </code>
/// Optional: PERF_N=100,250 (fleet sizes), PERF_CYCLES (measured cycles per phase), PERF_KEEP_HISTORY=1
/// (never start a new trajectory when the trip changes, so every ring holds two hours: an upper bound).
/// </summary>
public class TwinLoadBenchmark
{
    private const int WarmupCyclesPerPhase = 60;
    private const int CycleSec = 2;            // Twin:EvaluateEverySec
    private const int FillStepSec = 5;         // Twin:TrajectorySampleSeconds
    private const int FillSec = 2 * 3600;      // Twin:TrajectoryMinutes
    private const int SimStartSec = 6 * 3600;
    private const int VehiclesPerRoute = 10;

    private static int Cycles => EnvInts("PERF_CYCLES", [500])[0];

    private static int[] EnvInts(string name, int[] fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } v
            ? v.Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray()
            : fallback;

    /// <summary>Fleet size grows by adding routes; the number of buses per route stays the same.</summary>
    [PerfFact]
    public void CycleTime_ByFleetSize()
    {
        foreach (var n in EnvInts("PERF_N", [100, 250, 500, 1000, 2000]))
            RunFleet("cycle_by_fleet", n, VehiclesPerRoute, positionsPerCycle: [1, 4]);
    }

    /// <summary>Same fleet on fewer, busier routes: more candidate trips per vehicle and more pairs per route.</summary>
    [PerfFact]
    public void CycleTime_ByRouteDensity()
    {
        foreach (var perRoute in new[] { 10, 25, 50, 100 })
            RunFleet("cycle_by_density", 1000, perRoute, positionsPerCycle: [1]);
    }

    /// <summary>Building + encoding what the twin publishes (CPU only, no network).</summary>
    [PerfFact]
    public void Serialization_ByFleetSize()
    {
        foreach (var n in EnvInts("PERF_N", [100, 250, 500, 1000, 2000]))
        {
            var fleet = new Fleet(n, VehiclesPerRoute);
            var twin = new TwinPipeline(fleet.Network);
            for (var i = 0; i < 360; i++) twin.Match(fleet.Next(FillStepSec, declareTrip: true));

            var twins = twin.State.Snapshot();
            var positions = twins.Select(t => t.Position).ToList();
            var matches = twins.Where(t => t.Match is not null).ToDictionary(t => t.VehicleId, t => t.Match!);
            var now = DateTimeOffset.UtcNow;
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

            void Measure(string what, Func<int> encode)
            {
                for (var i = 0; i < 200; i++) encode();
                var times = new double[Cycles];
                var bytes = 0;
                for (var i = 0; i < times.Length; i++)
                {
                    var t = Stopwatch.GetTimestamp();
                    bytes = encode();
                    times[i] = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                }
                PerfReport.Append("serialization", $"payload,vehicles,iterations,bytes,{Stats.Header("encode")}",
                    $"{what},{twins.Count},{times.Length},{bytes},{Stats.Of(times)}");
            }

            Measure("gtfs_rt_vehicle_positions", () => GtfsRealtimeFeedBuilder.Build(positions, now, matches, "20261216").ToByteArray().Length);
            Measure("gtfs_rt_trip_updates", () => TripUpdatesFeedBuilder.Build(twins, fleet.Network, now).ToByteArray().Length);
            Measure("signalr_twin_json_by_route", () => twins.GroupBy(t => t.RouteId)
                .Sum(g => JsonSerializer.SerializeToUtf8Bytes(g.Select(TwinVehicleDto.From).ToList(), json).Length));
        }
    }

    private static void RunFleet(string report, int n, int perRoute, int[] positionsPerCycle)
    {
        var fleet = new Fleet(n, perRoute);
        // The twin is only ever reached through this one slot, so clearing it really frees its state.
        var slot = NewTwin(fleet.Network);
        FillRings(fleet, slot);

        foreach (var perCycle in positionsPerCycle)
        foreach (var declared in new[] { true, false })
            MeasurePhase(report, fleet, slot, n, perRoute, perCycle, declared);

        MeasureMemory(report, slot, n, perRoute);
        GC.KeepAlive(fleet);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TwinPipeline?[] NewTwin(TransitNetwork net) => [new TwinPipeline(net)];

    /// <summary>Two simulated hours, so the trajectories are as long as in a twin that has been up for a while.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FillRings(Fleet fleet, TwinPipeline?[] slot)
    {
        var twin = slot[0]!;
        for (var i = 0; i < FillSec / FillStepSec; i++)
        {
            twin.Match(fleet.Next(FillStepSec, declareTrip: true));
            if (i % 2 == 1) twin.Headways(fleet.Unix);
            twin.PruneIfDue(fleet.Unix);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void MeasurePhase(string report, Fleet fleet, TwinPipeline?[] slot, int n, int perRoute, int perCycle, bool declared)
    {
        var twin = slot[0]!;
        var cycles = Cycles;
        double[] match = new double[cycles], headway = new double[cycles], bunching = new double[cycles], total = new double[cycles];
        long positions = 0, matched = 0, allocated = 0, pairs = 0;
        int g0 = 0, g1 = 0, g2 = 0;

        for (var i = -WarmupCyclesPerPhase; i < cycles; i++)
        {
            if (i == 0) (g0, g1, g2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));

            // Everything one tick finds in the queue, prepared outside the stopwatch.
            var queued = new List<VehiclePosition>();
            for (var k = 0; k < perCycle; k++) queued.AddRange(fleet.Next((double)CycleSec / perCycle, declared));

            var a0 = GC.GetAllocatedBytesForCurrentThread();
            var t0 = Stopwatch.GetTimestamp();
            var ok = twin.Match(queued);
            var t1 = Stopwatch.GetTimestamp();
            var samples = twin.Headways(fleet.Unix);
            var t2 = Stopwatch.GetTimestamp();
            twin.Bunching(samples, fleet.Unix);
            var t3 = Stopwatch.GetTimestamp();
            var alloc = GC.GetAllocatedBytesForCurrentThread() - a0;
            twin.State.DrainChanged();
            twin.PruneIfDue(fleet.Unix);
            if (i < 0) continue;

            match[i] = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
            headway[i] = Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds;
            bunching[i] = Stopwatch.GetElapsedTime(t2, t3).TotalMilliseconds;
            total[i] = Stopwatch.GetElapsedTime(t0, t3).TotalMilliseconds;
            positions += queued.Count;
            matched += ok;
            allocated += alloc;
            pairs += samples.Count;
        }

        PerfReport.Append(report,
            "vehicles_target,vehicles_mean,vehicles_per_route,trips_in_network,positions_per_vehicle,mode,cycles,matched_pct,pairs_mean,ring_samples_mean,"
            + string.Join(',', Stats.Header("match"), Stats.Header("headway"), Stats.Header("bunching"), Stats.Header("total"))
            + ",match_positions_per_sec,alloc_kb_per_cycle,gen0,gen1,gen2,server_gc",
            string.Create(CultureInfo.InvariantCulture,
                $"{n},{(double)positions / cycles / perCycle:F1},{perRoute},{fleet.Network.Trips.Count},{perCycle},{(declared ? "declared" : "inferred")},{cycles},{100.0 * matched / positions:F2},{(double)pairs / cycles:F1},{twin.MeanRingSamples:F0},{Stats.Of(match)},{Stats.Of(headway)},{Stats.Of(bunching)},{Stats.Of(total)},{positions / (match.Sum() / 1000):F0},{allocated / 1024.0 / cycles:F0},{GC.CollectionCount(0) - g0},{GC.CollectionCount(1) - g1},{GC.CollectionCount(2) - g2},{GCSettings.IsServerGC}"));
    }

    /// <summary>Retained memory: the live heap with the twin's state minus the same heap once only that state is released.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void MeasureMemory(string report, TwinPipeline?[] slot, int n, int perRoute)
    {
        var (vehicles, ring) = Describe(slot);
        var with = LiveBytes();
        slot[0] = null;
        var without = LiveBytes();
        PerfReport.Append(report + "_memory", "vehicles_target,vehicles_known,vehicles_per_route,ring_samples_mean,state_bytes,bytes_per_vehicle",
            string.Create(CultureInfo.InvariantCulture, $"{n},{vehicles},{perRoute},{ring:F0},{with - without},{(with - without) / Math.Max(1, vehicles)}"));

        static long LiveBytes()
        {
            for (var i = 0; i < 3; i++)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
            }
            // GC.GetTotalMemory reports about twice the live bytes here right after a compacting
            // collection (.NET 10 runtime); heap size minus fragmentation matches the array sizes.
            var info = GC.GetGCMemoryInfo(GCKind.FullBlocking);
            return info.HeapSizeBytes - info.FragmentedBytes;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (int, double) Describe(TwinPipeline?[] s) => (s[0]!.State.Count, s[0]!.MeanRingSamples);
    }

    /// <summary>
    /// The computing part of <see cref="TwinService"/>'s tick, built from the same production types.
    /// <see cref="Match"/> and <see cref="PruneIfDue"/> mirror its private methods; keep them in step.
    /// </summary>
    private sealed class TwinPipeline(TransitNetwork net)
    {
        private const double NewRunBackwardM = 150;
        private static readonly bool KeepHistory = Environment.GetEnvironmentVariable("PERF_KEEP_HISTORY") == "1";

        private readonly TwinOptions _options = new();
        private readonly ServiceClock _clock = ServiceClock.Bucharest();
        private readonly TripMatcher _matcher = new(new MatcherOptions());
        private readonly BunchingDetector _bunching = new(new TwinOptions().ToBunchingOptions());
        private readonly Dictionary<string, Ring> _trajectories = new(StringComparer.Ordinal);

        private long _lastPrune;

        public NetworkState State { get; } = new();

        public double MeanRingSamples => _trajectories.Count == 0 ? 0 : _trajectories.Values.Average(r => r.Samples.Count);

        /// <summary>Same as TwinService.PruneStale: every 30 s forget vehicles silent for 120 s.</summary>
        public void PruneIfDue(long now)
        {
            if (now - _lastPrune < 30) return;
            _lastPrune = now;
            foreach (var id in State.Prune(DateTimeOffset.FromUnixTimeSeconds(now), TimeSpan.FromSeconds(120)))
            {
                _matcher.Forget(id);
                _trajectories.Remove(id);
            }
        }

        private sealed class Ring
        {
            public readonly List<TwinSample> Samples = [];
            public IReadOnlyList<TwinSample> Published = [];
            public long? LastSampleTs;
            public string? TripId;
            public string? PatternId;
        }

        /// <summary>Returns how many positions were matched to a trip.</summary>
        public int Match(IReadOnlyList<VehiclePosition> queued)
        {
            var matched = 0;
            foreach (var p in queued)
            {
                var (_, serviceSec) = _clock.At(p.Timestamp);
                var match = _matcher.Update(new VehicleObservation(p.VehicleId, p.RouteId, p.DirectionId, p.TripId,
                    new GeoPoint(p.Latitude, p.Longitude), p.Speed > 0 ? p.Heading : null, p.Speed, p.Timestamp), net, serviceSec);
                if (match is not null) matched++;
                State.Update(new VehicleTwin(p, match, Sample(p, match)));
            }
            return matched;
        }

        private IReadOnlyList<TwinSample> Sample(VehiclePosition p, TripMatch? match)
        {
            if (match is null) return [];
            if (!_trajectories.TryGetValue(p.VehicleId, out var ring)) _trajectories[p.VehicleId] = ring = new Ring();
            if (ring.TripId != match.TripId)
            {
                if (!KeepHistory && (ring.PatternId != match.PatternId
                    || (ring.Samples.Count > 0 && match.DistanceAlongM < ring.Samples[^1].DistanceAlongM - NewRunBackwardM)))
                {
                    ring.Samples.Clear();
                    ring.Published = [];
                    ring.LastSampleTs = null;
                }
                ring.TripId = match.TripId;
                ring.PatternId = match.PatternId;
            }
            if (ring.LastSampleTs is not { } last || p.Timestamp - last >= _options.TrajectorySampleSeconds)
            {
                ring.Samples.Add(new TwinSample(p.Timestamp, match.DistanceAlongM));
                ring.LastSampleTs = p.Timestamp;
                var cutoff = p.Timestamp - _options.TrajectoryMinutes * 60L;
                ring.Samples.RemoveAll(s => s.UnixTime < cutoff);
                ring.Published = ring.Samples.ToArray();
            }
            return ring.Published;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public IReadOnlyList<HeadwaySample> Headways(long now) =>
            HeadwayEvaluator.Compute(State.Snapshot(), net, now, _options.HeadwayMaxAgeSec);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Bunching(IReadOnlyList<HeadwaySample> samples, long now) => _bunching.Evaluate(samples, now);
    }

    /// <summary>
    /// N buses reporting noisy positions, as the ingestion would forward them. The simulator gives a
    /// vehicle per trip; here a bus that finishes a trip takes over the least advanced spare trip of its
    /// route, so every bus reports without a pause.
    /// </summary>
    private sealed class Fleet
    {
        private const double GpsNoiseM = 8;

        private readonly SimulationEngine _engine;
        private readonly Dictionary<string, string> _busOfTrip = new(StringComparer.Ordinal);
        private readonly Dictionary<int, Stack<string>> _freeBuses = [];
        private readonly SimRandom _noise = SimRandom.For(20261222, "fleet", 0, "gps");
        private readonly int _size;
        private readonly long _midnightUnix;

        public Fleet(int size, int perRoute)
        {
            _size = size;
            var routes = (int)Math.Ceiling((double)size / perRoute);
            Network = SyntheticCity.Build(routes, perRoute, SimStartSec - 3600, 23 * 3600);
            for (var i = 0; i < size; i++)
            {
                var route = i % routes + 1;
                if (!_freeBuses.TryGetValue(route, out var free)) _freeBuses[route] = free = new Stack<string>();
                free.Push($"route_{route}_bus_{i / routes}");
            }

            _midnightUnix = new DateTimeOffset(Network.ServiceDate.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(2)).ToUnixTimeSeconds();
            // The network holds the whole service day; only the trips the benchmark can reach are driven.
            var lastStart = SimStartSec + FillSec + 4 * (WarmupCyclesPerPhase + Cycles) * CycleSec + 600;
            _engine = new SimulationEngine(Network,
                new SimulationScenario(Network.RouteIds.ToList(), null, SimStartSec - 3600, lastStart, []), new SimulationOptions(Seed: 5));
            _engine.Step(3600);
        }

        public TransitNetwork Network { get; }

        public long Unix => _midnightUnix + (long)_engine.NowSec;

        /// <summary>Advances the simulation and reports one position per bus.</summary>
        public List<VehiclePosition> Next(double dtSec, bool declareTrip)
        {
            _engine.Step(dtSec);
            var onRoad = _engine.Vehicles.ToDictionary(v => v.TripId, StringComparer.Ordinal);
            foreach (var (tripId, bus) in _busOfTrip.Where(x => !onRoad.ContainsKey(x.Key)).ToList())
            {
                _busOfTrip.Remove(tripId);
                _freeBuses[Network.Trips[tripId].RouteId].Push(bus);
            }
            if (_busOfTrip.Count < _size)
                foreach (var v in _engine.Vehicles.OrderBy(v => v.DistM).ThenBy(v => v.TripId, StringComparer.Ordinal))
                    if (!_busOfTrip.ContainsKey(v.TripId) && _freeBuses[v.RouteId].TryPop(out var bus))
                        _busOfTrip[v.TripId] = bus;

            var result = new List<VehiclePosition>(_size);
            foreach (var v in _engine.Vehicles)
            {
                if (!_busOfTrip.TryGetValue(v.TripId, out var bus)) continue;
                var p = Geodesy.FromLocal(v.Position, new LocalPoint(GpsNoiseM * _noise.NextNormal(), GpsNoiseM * _noise.NextNormal()));
                result.Add(new VehiclePosition
                {
                    VehicleId = bus, RouteId = v.RouteId, DirectionId = v.DirectionId,
                    TripId = declareTrip ? v.TripId : null, RouteNumber = "1", Status = "in_transit",
                    Latitude = p.Lat, Longitude = p.Lon, Speed = v.SpeedMps * 3.6, Heading = v.HeadingDeg, Timestamp = Unix
                });
            }
            return result;
        }
    }

    /// <summary>
    /// R identical two-way routes: 25 stops 400 m apart on a winding 9.6 km shape with a point every
    /// 50 m. The headway is chosen so that about <c>perRoute</c> buses (10% spare) are under way.
    /// </summary>
    private static class SyntheticCity
    {
        private const int Stops = 25;
        private const double StopSpacingM = 400;
        private const double PointSpacingM = 50;
        private const int RunSec = 70;

        public static TransitNetwork Build(int routes, int perRoute, int fromSec, int toSec)
        {
            // Trip time = 24 x (run + dwell) and dwell = 6 s + 2.5 s per boarding at 1 passenger/min,
            // so buses under way = 2 x trip time / headway gives the headway below.
            var headway = Math.Max(20, (int)(2.0 * (Stops - 1) * (RunSec + 6) / (perRoute * 1.1 - 2)));
            var dwell = (int)Math.Round(6 + 2.5 * headway / 60);

            var trips = new List<GtfsTripRow>();
            var stopTimes = new List<GtfsStopTimeRow>();
            var shapes = new List<GtfsShapePointRow>();
            var stops = new List<StopInfo>();

            for (var r = 1; r <= routes; r++)
            for (var dir = 0; dir < 2; dir++)
            {
                var origin = new GeoPoint(45.70 + r % 20 * 0.003, 23.95 + r / 20 * 0.02);
                GeoPoint At(double m)
                {
                    var along = dir == 0 ? m : (Stops - 1) * StopSpacingM - m;
                    return Geodesy.FromLocal(origin, new LocalPoint(120 * Math.Sin(along / 500) + dir * 8, along));
                }

                var shapeId = $"S{r}-{dir}";
                var points = (int)((Stops - 1) * StopSpacingM / PointSpacingM) + 1;
                for (var i = 0; i < points; i++)
                {
                    var p = At(i * PointSpacingM);
                    shapes.Add(new GtfsShapePointRow(shapeId, i + 1, p.Lat, p.Lon));
                }

                var firstStop = r * 1000 + dir * 100;
                for (var i = 0; i < Stops; i++) stops.Add(new StopInfo(firstStop + i, $"R{r}/{dir}/{i}", At(i * StopSpacingM)));

                for (var start = fromSec + r * 37 % headway; start <= toSec; start += headway)
                {
                    var id = $"R{r}-{dir}-{start}";
                    trips.Add(new GtfsTripRow(id, r, dir, "WEEKDAY", shapeId));
                    for (var i = 0; i < Stops; i++)
                    {
                        var arrival = start + i * (RunSec + dwell);
                        stopTimes.Add(new GtfsStopTimeRow(id, (i + 1) * 10, firstStop + i,
                            GtfsTime.Format(arrival), GtfsTime.Format(i == 0 || i == Stops - 1 ? arrival : arrival + dwell)));
                    }
                }
            }

            return TransitNetworkBuilder.Build(new GtfsSnapshot(trips, stopTimes, shapes, stops),
                new DateOnly(2026, 12, 16), new HashSet<string> { "WEEKDAY" });
        }
    }
}
