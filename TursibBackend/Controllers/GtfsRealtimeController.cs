using System.Globalization;
using Google.Protobuf;
using Microsoft.AspNetCore.Mvc;
using TursibBackend.Services.Events;
using TursibBackend.Services.Twin;

namespace TursibBackend.Controllers
{
    /// <summary>
    /// Standard GTFS-Realtime feeds, consumable by any GTFS-RT client
    /// (Google Maps-style apps, OneBusAway, validators): vehicle positions and, from the
    /// digital twin (stage 3D), trip updates. Both are empty when the twin is off.
    /// </summary>
    [ApiController]
    [Route("gtfs-rt")]
    public class GtfsRealtimeController : ControllerBase
    {
        private readonly LiveVehicleState _state;
        private readonly NetworkState _twin;

        public GtfsRealtimeController(LiveVehicleState state, NetworkState twin)
        {
            _state = state;
            _twin = twin;
        }

        /// <summary>Binary protobuf; add ?format=json for a readable version.</summary>
        [HttpGet("vehicle-positions")]
        [HttpGet("vehicle-positions.pb")]
        public IActionResult VehiclePositions([FromQuery] string? format = null)
        {
            // Enrich with matched trip ids when the twin has them.
            var matches = _twin.Snapshot()
                .Where(t => t.Match is not null)
                .ToDictionary(t => t.VehicleId, t => t.Match!, StringComparer.Ordinal);
            var startDate = _twin.Network?.ServiceDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

            var startDates = _twin.Snapshot()   // a bus still on yesterday's trip keeps yesterday's date
                .Where(t => t.ServiceDate is not null)
                .ToDictionary(t => t.VehicleId, t => t.ServiceDate!.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture), StringComparer.Ordinal);
            var feed = GtfsRealtimeFeedBuilder.Build(_state.Snapshot(), DateTimeOffset.UtcNow, matches, startDate, startDates);
            return Serve(feed, format);
        }

        /// <summary>Trip updates (trip, vehicle, delay, next stop) from the twin. Binary protobuf; ?format=json.</summary>
        [HttpGet("trip-updates")]
        [HttpGet("trip-updates.pb")]
        public IActionResult TripUpdates([FromQuery] string? format = null)
        {
            var feed = TripUpdatesFeedBuilder.Build(_twin.Snapshot(), _twin.Network, DateTimeOffset.UtcNow);
            return Serve(feed, format);
        }

        private IActionResult Serve(IMessage feed, string? format)
        {
            Response.Headers.CacheControl = "no-cache";
            return string.Equals(format, "json", StringComparison.OrdinalIgnoreCase)
                ? Content(JsonFormatter.Default.Format(feed), "application/json")
                : File(feed.ToByteArray(), "application/x-protobuf");
        }
    }
}
