using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tursib.Transit.Experiments;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Simulation;
using Tursib.Transit.WhatIf;
using TursibBackend.Services.Twin;

namespace TursibBackend.Controllers
{
    /// <summary>
    /// A mean with the half-width of its 95% confidence interval; null when it could not be measured
    /// (waiting needs a stop that at least three buses pass).
    /// </summary>
    public sealed record MeanDto(double? Mean, double? Ci95)
    {
        public static MeanDto From(MeanCi m) => new(Finite(m.Mean), Finite(m.HalfWidth95));

        private static double? Finite(double v) => double.IsFinite(v) ? Math.Round(v, 4) : null; // JSON has no NaN
    }

    public sealed record WhatIfStopDto(int Id, string Name);

    /// <param name="Stops">Stops of the line's main route, in travel order.</param>
    public sealed record WhatIfLineDto(string Date, IReadOnlyList<WhatIfStopDto> Stops);

    /// <summary>Times are HH:mm; at least one change is needed.</summary>
    public sealed record WhatIfRequestDto(
        int RouteId, int DirectionId, string? Date, string? From, string? To,
        int? HeadwaySec, int? ExtraTrips, int? ClosedFromStopId, int? ClosedToStopId, int? DetourSec);

    public sealed record WhatIfOutcomeDto(int Trips, int PeakBuses, double VehicleKm, MeanDto WaitSec, MeanDto TripTimeSec, MeanDto HeadwayCv, MeanDto BunchingEpisodes)
    {
        public static WhatIfOutcomeDto From(WhatIfOutcome o) => new(o.Trips, o.PeakBuses, Math.Round(o.VehicleKm, 1),
            MeanDto.From(o.MeanWaitSec), MeanDto.From(o.TripTimeSec), MeanDto.From(o.HeadwayCv), MeanDto.From(o.BunchingEpisodes));
    }

    public sealed record WhatIfClosedStopDto(int Id, string Name, double PassengersPerHour, double WalkM);

    public sealed record WhatIfResultDto(
        string Date, int Seeds, WhatIfOutcomeDto Today, WhatIfOutcomeDto Changed,
        MeanDto DeltaWaitSec, MeanDto DeltaTripTimeSec, MeanDto DeltaHeadwayCv, MeanDto DeltaBunchingEpisodes,
        IReadOnlyList<WhatIfClosedStopDto> ClosedStops);

    /// <summary>
    /// What-if scenarios for the dispatcher console (ADR-015): a changed frequency, extra trips or a
    /// closed street, simulated against the timetable of the day. Runs in process from the GTFS data,
    /// so it needs neither Kafka nor the live twin, and changes nothing. Admin only: it costs CPU.
    /// </summary>
    [ApiController]
    [Route("api/whatif")]
    [Authorize(Roles = "Admin")]
    public class WhatIfController(TransitNetworkProvider networks, ServiceClock clock) : ControllerBase
    {
        private const int Seeds = 30;
        private const int MaxWindowSec = 6 * 3600;
        private const int MinHeadwaySec = 120;
        private const int MaxExtraTrips = 30;
        private const int MaxDetourSec = 3600;

        /// <summary>GET /api/whatif/line?routeId=&amp;directionId=&amp;date= — the stops a closure can name.</summary>
        [HttpGet("line")]
        public async Task<ActionResult<WhatIfLineDto>> Line([FromQuery] int routeId, [FromQuery] int directionId, [FromQuery] string? date, CancellationToken ct)
        {
            if (!TryDate(date, out var day)) return BadRequest(new { message = "date must be yyyy-MM-dd" });
            var net = await networks.GetAsync(day, ct);
            if (net?.CanonicalPattern(routeId, directionId) is not { } pattern)
                return NotFound(new { message = "No service for this line, direction and date." });
            return Ok(new WhatIfLineDto(Iso(day), pattern.StopIds.Select(id => new WhatIfStopDto(id, net.Stops[id].Name)).ToList()));
        }

        /// <summary>POST /api/whatif — runs the comparison (30 seeds each side).</summary>
        [HttpPost]
        public async Task<ActionResult<WhatIfResultDto>> Run([FromBody] WhatIfRequestDto r, CancellationToken ct)
        {
            if (!TryDate(r.Date, out var day)) return BadRequest(new { message = "date must be yyyy-MM-dd" });
            if (!TryTime(r.From, out var from) || !TryTime(r.To, out var to) || to <= from || to - from > MaxWindowSec)
                return BadRequest(new { message = "from and to must be HH:mm, in order and at most 6 hours apart" });
            if (r.HeadwaySec is < MinHeadwaySec or > MaxWindowSec) return BadRequest(new { message = $"headwaySec must be at least {MinHeadwaySec}" });
            if (r.ExtraTrips is < 1 or > MaxExtraTrips) return BadRequest(new { message = $"extraTrips must be 1-{MaxExtraTrips}" });
            if (r.DetourSec is < 0 or > MaxDetourSec) return BadRequest(new { message = $"detourSec must be 0-{MaxDetourSec}" });
            if (r.ClosedFromStopId is null != r.ClosedToStopId is null) return BadRequest(new { message = "a closure needs both closedFromStopId and closedToStopId" });

            var changes = new List<ServiceChange>();
            if (r.HeadwaySec is { } headway) changes.Add(new SetHeadway(headway));
            if (r.ExtraTrips is { } extra) changes.Add(new AddTrips(extra));
            if (r.ClosedFromStopId is { } first && r.ClosedToStopId is { } last) changes.Add(new CloseStreet(first, last, r.DetourSec ?? 0));

            var net = await networks.GetAsync(day, ct);
            if (net is null) return NotFound(new { message = "No service on this date." });
            try
            {
                var result = WhatIfRunner.Run(net, new WhatIfRequest(r.RouteId, r.DirectionId, from, to, changes), SimulationOptions.Calibrated, Seeds);
                return Ok(new WhatIfResultDto(Iso(day), result.Seeds, WhatIfOutcomeDto.From(result.Today), WhatIfOutcomeDto.From(result.Changed),
                    MeanDto.From(result.DeltaWaitSec), MeanDto.From(result.DeltaTripTimeSec), MeanDto.From(result.DeltaHeadwayCv), MeanDto.From(result.DeltaBunchingEpisodes),
                    result.ClosedStops.Select(s => new WhatIfClosedStopDto(s.StopId, s.Name, Math.Round(s.PassengersPerHour, 1), Math.Round(s.WalkM))).ToList()));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private bool TryDate(string? date, out DateOnly day)
        {
            day = clock.Today();
            return string.IsNullOrWhiteSpace(date) || DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
        }

        private static bool TryTime(string? text, out int sec)
        {
            sec = 0;
            if (!TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return false;
            sec = t.Hour * 3600 + t.Minute * 60;
            return true;
        }
    }
}
