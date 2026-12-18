using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tursib.Transit.Gtfs;
using TursibBackend.Data;
using TursibBackend.Services.Twin;

namespace TursibBackend.Controllers
{
    /// <summary>
    /// Persisted bus-bunching episodes written by the digital twin (stage 4A, ADR-009), for the
    /// dispatcher console and later analysis. Admin only.
    /// </summary>
    [ApiController]
    [Route("api/bunching")]
    [Authorize(Roles = "Admin")]
    public class BunchingController : ControllerBase
    {
        public static readonly TimeSpan MaxWindow = TimeSpan.FromDays(7);
        private const int MaxRows = 5_000;

        private readonly ApplicationDbContext _db;
        private readonly ServiceClock _clock;

        public BunchingController(ApplicationDbContext db, ServiceClock clock)
        {
            _db = db;
            _clock = clock;
        }

        /// <summary>
        /// GET /api/bunching/events?from=&amp;to=&amp;routeId= — episodes that overlap [from, to), newest
        /// first. <c>from</c>/<c>to</c> are unix seconds or ISO 8601; default is the last 24 hours;
        /// the window may be at most 7 days.
        /// </summary>
        [HttpGet("events")]
        public async Task<IActionResult> Events(
            [FromQuery] string? from,
            [FromQuery] string? to,
            [FromQuery] int? routeId,
            CancellationToken ct)
        {
            var nowUtc = DateTimeOffset.UtcNow;

            DateTimeOffset toAt = nowUtc;
            if (!string.IsNullOrWhiteSpace(to) && !TryParseInstant(to, out toAt))
                return BadRequest(new { message = "'to' must be unix seconds or an ISO 8601 time" });

            var fromAt = toAt - TimeSpan.FromHours(24);
            if (!string.IsNullOrWhiteSpace(from) && !TryParseInstant(from, out fromAt))
                return BadRequest(new { message = "'from' must be unix seconds or an ISO 8601 time" });

            if (toAt <= fromAt)
                return BadRequest(new { message = "'to' must be after 'from'" });
            if (toAt - fromAt > MaxWindow)
                return BadRequest(new { message = $"The window can be at most {MaxWindow.TotalDays:0} days" });

            var fromUtc = fromAt.UtcDateTime;
            var toUtc = toAt.UtcDateTime;

            var query = _db.BunchingEvents.AsNoTracking()
                .Where(e => e.StartedAt < toUtc && (e.EndedAt == null || e.EndedAt >= fromUtc));
            if (routeId is not null)
                query = query.Where(e => e.RouteId == routeId);

            var rows = await query
                .OrderByDescending(e => e.StartedAt).ThenBy(e => e.Id)
                .Take(MaxRows)
                .ToListAsync(ct);

            return Ok(rows.Select(e => e.ToDto()).ToList());
        }

        /// <summary>
        /// GET /api/bunching/summary?date=yyyy-MM-dd — per route, the episodes that started on that
        /// local (Europe/Bucharest) day and how many of them are still open. Default: today.
        /// </summary>
        [HttpGet("summary")]
        public async Task<IActionResult> Summary([FromQuery] string? date, CancellationToken ct)
        {
            DateOnly day;
            if (string.IsNullOrWhiteSpace(date))
                day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, _clock.TimeZone).DateTime);
            else if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                return BadRequest(new { message = "date must be yyyy-MM-dd" });

            var fromUtc = LocalMidnightUtc(day);
            var toUtc = LocalMidnightUtc(day.AddDays(1));

            var summary = await _db.BunchingEvents.AsNoTracking()
                .Where(e => e.StartedAt >= fromUtc && e.StartedAt < toUtc)
                .GroupBy(e => e.RouteId)
                .Select(g => new BunchingSummaryDto(g.Key, g.Count(), g.Count(e => e.EndedAt == null)))
                .ToListAsync(ct);

            return Ok(summary.OrderBy(s => s.RouteId).ToList());
        }

        private DateTime LocalMidnightUtc(DateOnly day)
        {
            var local = day.ToDateTime(TimeOnly.MinValue);
            var offset = _clock.TimeZone.GetUtcOffset(local);
            return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
        }

        /// <summary>Unix seconds (digits only) or an ISO 8601 / RFC 3339 time (no zone means UTC).</summary>
        private static bool TryParseInstant(string value, out DateTimeOffset instant)
        {
            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var unix))
            {
                try
                {
                    instant = DateTimeOffset.FromUnixTimeSeconds(unix);
                    return true;
                }
                catch (ArgumentOutOfRangeException)
                {
                    instant = default;
                    return false;
                }
            }
            return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out instant);
        }
    }
}
