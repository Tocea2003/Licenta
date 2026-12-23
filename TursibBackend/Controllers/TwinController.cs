using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Headways;
using Tursib.Transit.Network;
using TursibBackend.Services.Twin;

namespace TursibBackend.Controllers
{
    /// <summary>
    /// Digital twin: the scheduled network of a service day (stops, shapes, patterns, trips) and,
    /// from the live twin service (stage 3D), the matched vehicles, their stop predictions and the
    /// time–distance data for the Marey chart. Public and read-only, like the GTFS feed it comes
    /// from. The live endpoints return empty when the twin is off (no Kafka in production).
    /// </summary>
    [ApiController]
    [Route("api/twin")]
    public class TwinController : ControllerBase
    {
        private readonly TransitNetworkProvider _networks;
        private readonly NetworkState _state;
        private readonly ServiceClock _clock;
        private readonly TwinOptions _options;

        public TwinController(TransitNetworkProvider networks, NetworkState state, ServiceClock clock, IOptions<TwinOptions> options)
        {
            _options = options.Value;
            _networks = networks;
            _state = state;
            _clock = clock;
        }

        /// <summary>GET /api/twin/network?date=yyyy-MM-dd (default: today in Europe/Bucharest).</summary>
        [HttpGet("network")]
        public async Task<ActionResult<TransitNetworkDto>> GetNetwork([FromQuery] string? date, CancellationToken ct)
        {
            DateOnly day;
            if (string.IsNullOrWhiteSpace(date))
                day = _clock.Today();
            else if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                return BadRequest(new { message = "date must be yyyy-MM-dd" });

            var network = await _networks.GetAsync(day, ct);
            if (network is null)
                return NotFound(new { message = $"No scheduled service on {day:yyyy-MM-dd}." });

            return Ok(network.ToDto());
        }

        /// <summary>GET /api/twin/vehicles?routeId= — the twin's matched vehicles (empty when the twin is off).</summary>
        [HttpGet("vehicles")]
        public ActionResult<IReadOnlyList<TwinVehicleDto>> GetVehicles([FromQuery] int? routeId)
        {
            var twins = routeId is int id ? _state.ForRoute(id) : _state.Snapshot();
            return Ok(twins
                .OrderBy(t => t.VehicleId, StringComparer.Ordinal)
                .Select(TwinVehicleDto.From)
                .ToList());
        }

        /// <summary>GET /api/twin/stops/{stopId}/predictions — predicted arrivals at a stop, soonest first.</summary>
        [HttpGet("stops/{stopId:int}/predictions")]
        public ActionResult<IReadOnlyList<object>> GetStopPredictions(int stopId)
        {
            var (today, nowSec) = _clock.At(DateTimeOffset.UtcNow);
            if (_state.Network is { } current) // seconds on the loaded day's time line
                nowSec += (today.DayNumber - current.ServiceDate.DayNumber) * 86_400;
            var result = _state.StopPredictions(stopId).Select(p => new
            {
                p.VehicleId,
                p.TripId,
                p.RouteId,
                p.DirectionId,
                p.StopId,
                p.StopIndex,
                p.ScheduledArrivalSec,
                scheduledArrival = GtfsTime.Format(p.ScheduledArrivalSec),
                delaySec = Math.Round(p.DelaySec),
                predictedArrivalSec = Math.Round(p.PredictedArrivalSec),
                etaSec = Math.Max(0, (int)Math.Round(p.PredictedArrivalSec) - p.DayOffsetSec - nowSec)
            }).ToList();
            return Ok(result);
        }

        /// <summary>
        /// GET /api/twin/routes/{routeId}/headways?directionId= — the current headway between each
        /// pair of consecutive matched vehicles (observed vs scheduled, with a bunching severity),
        /// plus mean headway, CV and the passengers' mean wait. Empty when the twin is off.
        /// </summary>
        [HttpGet("routes/{routeId:int}/headways")]
        public ActionResult<RouteHeadwaysDto> GetHeadways(int routeId, [FromQuery] int? directionId)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var net = _state.Network;
            if (net is null)
                return Ok(RouteHeadwaysDto.Empty(routeId, directionId, now));

            var samples = HeadwayEvaluator.Compute(_state.ForRoute(routeId, directionId), net, now, _options.HeadwayMaxAgeSec)
                .Where(s => s.RouteId == routeId && (directionId is null || s.DirectionId == directionId))
                .ToList();
            return Ok(RouteHeadwaysDto.From(routeId, directionId, now, samples, _options.ToBunchingOptions()));
        }

        /// <summary>
        /// GET /api/twin/routes/{routeId}/trajectories?directionId=&amp;minutes= — time–distance data for the
        /// stage-4D Marey chart: the canonical stop distances, the vehicles' observed trajectories and the
        /// scheduled trip lines. Empty when the twin is off.
        /// </summary>
        [HttpGet("routes/{routeId:int}/trajectories")]
        public ActionResult<RouteTrajectoriesDto> GetTrajectories(int routeId, [FromQuery] int directionId = 0, [FromQuery] int minutes = 120)
        {
            var net = _state.Network;
            var empty = new RouteTrajectoriesDto(routeId, directionId, net?.ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                0, [], [], []);
            if (net is null)
                return Ok(empty);

            var pattern = net.CanonicalPattern(routeId, directionId);
            if (pattern is null)
                return Ok(empty);

            var shapeLength = net.ShapeOf(pattern).LengthM;
            var stops = new List<CanonicalStopDto>(pattern.StopCount);
            for (var i = 0; i < pattern.StopCount; i++)
            {
                var name = net.Stops.TryGetValue(pattern.StopIds[i], out var s) ? s.Name : string.Empty;
                stops.Add(new CanonicalStopDto(pattern.StopIds[i], name, pattern.StopDistM[i]));
            }

            var since = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Math.Max(1, minutes) * 60L;
            var vehicles = _state.ForRoute(routeId, directionId)
                .Where(t => t.Match is not null)
                .OrderBy(t => t.VehicleId, StringComparer.Ordinal)
                .Select(t => new VehicleTrajectoryDto(
                    t.VehicleId, t.Match!.TripId,
                    t.Trajectory.Where(p => p.UnixTime >= since).ToList()))
                .ToList();

            var scheduled = net.TripsFor(routeId, directionId)
                .Where(trip => trip.PatternId == pattern.PatternId)
                .OrderBy(trip => trip.StartSec)
                .Select(trip =>
                {
                    var points = new List<SchedulePointDto>(pattern.StopCount);
                    for (var i = 0; i < pattern.StopCount; i++)
                        points.Add(new SchedulePointDto(trip.DepSec[i], pattern.StopDistM[i]));
                    return new ScheduledTripDto(trip.TripId, points);
                })
                .ToList();

            return Ok(new RouteTrajectoriesDto(
                routeId, directionId, net.ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                shapeLength, stops, vehicles, scheduled));
        }
    }
}
