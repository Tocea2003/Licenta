using System.Text.Json;
using Tursib.Contracts;
using Tursib.Transit.Control;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace BusSimulator
{
    /// <summary>
    /// Schedule mode (<c>SIM_MODE=schedule</c>): instead of walking stop-to-stop with ad-hoc
    /// speeds (legacy mode), this drives the deterministic <see cref="SimulationEngine"/> from
    /// the digital-twin network and publishes real GTFS trips — each position carries its trip
    /// id, direction and next stop, so the feed is both realistic and usable as ground truth
    /// for the stage-3C trip matcher. The network comes from the backend twin endpoint or a
    /// local JSON file; the engine runs in real wall-clock time at the legacy ~0.5 s cadence.
    /// </summary>
    static class ScheduleMode
    {
        public static async Task RunAsync(IPositionPublisher publisher, HttpClient httpClient)
        {
            var sendTripId = ReadBool("SIM_SEND_TRIP_ID", true);
            var offsetMin = ReadInt("SIM_CLOCK_OFFSET_MIN", 0);
            var seed = ReadInt("SIM_SEED", 1);

            var clock = ServiceClock.Bucharest(TimeSpan.FromMinutes(offsetMin));
            var (serviceDate, _) = clock.At(DateTimeOffset.UtcNow);

            var net = await LoadNetwork(httpClient, serviceDate);
            Console.WriteLine($"🗺️  Twin network for {net.ServiceDate:yyyy-MM-dd}: " +
                              $"{net.Stops.Count} stops, {net.RouteIds.Count} routes, {net.Trips.Count} trips");

            var routeIds = ReadRoutes("SIM_ROUTES", net);
            Console.WriteLine($"🚌 Simulating {routeIds.Count} route(s): {string.Join(", ", routeIds)}");

            var routeMeta = await LoadRouteMeta(httpClient);

            // Start a window an hour before "now" and fast-forward so trips already under way show up.
            const int warmupSec = 3600;
            const int endSec = 30 * 3600;
            var nowSec = clock.At(DateTimeOffset.UtcNow).Sec;
            var startSec = Math.Max(0, nowSec - warmupSec);

            var scenario = new SimulationScenario(routeIds, DirectionId: null, startSec, endSec, []);
            var engine = new SimulationEngine(net, scenario, new SimulationOptions(Seed: seed));
            engine.Step(Math.Max(0, nowSec - startSec)); // catch up to real time
            Console.WriteLine($"▶️  Clock at {GtfsTime.Format(nowSec)} (offset {offsetMin} min); {engine.Vehicles.Count} vehicles under way.");
            // Live control (stage 4C): with an MQTT feed the buses also take holding commands.
            var executor = new HoldCommandExecutor(engine, requireTripMatch: sendTripId);
            await using var commands = await CommandListener.FromEnvironmentAsync();

            Console.WriteLine("📡 Publishing simulated positions every ~0.5 s. Press Ctrl+C to stop.\n");

            var lastWall = DateTimeOffset.UtcNow;
            var tick = 0;
            while (true)
            {
                var wall = DateTimeOffset.UtcNow;
                var dt = (wall - lastWall).TotalSeconds;
                lastWall = wall;
                var unix = wall.ToUnixTimeSeconds();
                if (commands is not null)
                    await commands.PumpAsync(executor, routeIds, Math.Max(0, dt), unix);
                else if (dt > 0)
                    engine.Step(dt);

                var updates = new List<Task>();
                foreach (var v in engine.Vehicles)
                    updates.Add(publisher.PublishAsync(ToPosition(v, net, routeMeta, sendTripId, unix)));
                await Task.WhenAll(updates);

                if (++tick % 30 == 0)
                    Console.WriteLine($"📡 Tick {tick} @ {GtfsTime.Format((int)engine.NowSec)}: {engine.Vehicles.Count} vehicles");

                await Task.Delay(500);
            }
        }

        private static VehiclePosition ToPosition(
            SimVehicleState v, TransitNetwork net, IReadOnlyDictionary<int, RouteInfo> meta,
            bool sendTripId, long unix)
        {
            int? nextStationId = null;
            string? nextStationName = null;
            if (net.Trips.TryGetValue(v.TripId, out var trip))
            {
                var pattern = net.PatternOf(trip);
                if (v.NextStopIndex >= 0 && v.NextStopIndex < pattern.StopCount)
                {
                    nextStationId = pattern.StopIds[v.NextStopIndex];
                    if (net.Stops.TryGetValue(nextStationId.Value, out var stop))
                        nextStationName = stop.Name;
                }
            }

            meta.TryGetValue(v.RouteId, out var route);

            return new VehiclePosition
            {
                VehicleId = v.VehicleId,
                RouteId = v.RouteId,
                RouteNumber = route?.RouteNumber ?? v.RouteId.ToString(),
                RouteName = route?.Name,
                Latitude = v.Position.Lat,
                Longitude = v.Position.Lon,
                Timestamp = unix,
                Speed = Math.Round(v.SpeedMps * 3.6, 1),
                Heading = Math.Round(v.HeadingDeg, 1),
                Occupancy = Math.Clamp((int)Math.Round(v.Load * 100.0 / 70.0), 0, 100),
                Status = MapStatus(v.Status),
                DirectionId = v.DirectionId,
                TripId = sendTripId ? v.TripId : null,
                NextStationId = nextStationId,
                NextStationName = nextStationName,
            };
        }

        private static string MapStatus(string simStatus) => simStatus switch
        {
            "running" => "in_transit",
            "holding" => "at_station",
            "dwelling" => "at_station",
            _ => "in_transit",
        };

        private static async Task<TransitNetwork> LoadNetwork(HttpClient httpClient, DateOnly serviceDate)
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

            var file = Environment.GetEnvironmentVariable("NETWORK_FILE");
            if (!string.IsNullOrWhiteSpace(file))
            {
                Console.WriteLine($"📄 Loading twin network from {file}");
                await using var stream = File.OpenRead(file);
                var dto = await JsonSerializer.DeserializeAsync<TransitNetworkDto>(stream, options)
                          ?? throw new InvalidDataException($"{file} did not contain a network.");
                return TransitNetwork.FromDto(dto);
            }

            var backend = Environment.GetEnvironmentVariable("BACKEND_URL")
                          ?? Program.ApiUrl.Replace("/api", "", StringComparison.Ordinal);
            var url = $"{backend.TrimEnd('/')}/api/twin/network?date={serviceDate:yyyy-MM-dd}";

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    Console.WriteLine($"🌐 GET {url}");
                    var json = await httpClient.GetStringAsync(url);
                    var dto = JsonSerializer.Deserialize<TransitNetworkDto>(json, options)
                              ?? throw new InvalidDataException("Twin network response was empty.");
                    return TransitNetwork.FromDto(dto);
                }
                catch (Exception ex) when (attempt < 5)
                {
                    var delay = Math.Min(attempt * 15, 120);
                    Console.WriteLine($"⚠️ Twin network load failed (attempt {attempt}): {ex.Message}. Retrying in {delay}s...");
                    await Task.Delay(TimeSpan.FromSeconds(delay));
                }
            }
        }

        private static async Task<IReadOnlyDictionary<int, RouteInfo>> LoadRouteMeta(HttpClient httpClient)
        {
            try
            {
                var json = await httpClient.GetStringAsync($"{Program.ApiUrl}/routes");
                var routes = Newtonsoft.Json.JsonConvert.DeserializeObject<List<RouteInfo>>(json) ?? [];
                return routes.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠️ Could not load route metadata ({ex.Message}); using route ids as numbers.");
                return new Dictionary<int, RouteInfo>();
            }
        }

        private static IReadOnlyList<int> ReadRoutes(string name, TransitNetwork net)
        {
            var raw = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(raw))
                return net.RouteIds.ToList();

            var ids = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var id) ? id : (int?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Where(id => net.RouteIds.Contains(id))
                .Distinct()
                .ToList();
            return ids.Count > 0 ? ids : net.RouteIds.ToList();
        }

        private static bool ReadBool(string name, bool fallback)
        {
            var raw = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            return raw.Trim().ToLowerInvariant() is "1" or "true" or "yes" or "on";
        }

        private static int ReadInt(string name, int fallback) =>
            int.TryParse(Environment.GetEnvironmentVariable(name), out var v) ? v : fallback;
    }
}
