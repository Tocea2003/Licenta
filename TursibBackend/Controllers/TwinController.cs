using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;
using TursibBackend.Services.Twin;

namespace TursibBackend.Controllers
{
    /// <summary>
    /// Digital twin: the scheduled network of a service day (stops, shapes, patterns, trips),
    /// for the simulator and the analysis tools. Public and read-only, like the GTFS feed it
    /// comes from.
    /// </summary>
    [ApiController]
    [Route("api/twin")]
    public class TwinController : ControllerBase
    {
        private readonly TransitNetworkProvider _networks;
        private readonly ServiceClock _clock;

        public TwinController(TransitNetworkProvider networks, ServiceClock clock)
        {
            _networks = networks;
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
    }
}
