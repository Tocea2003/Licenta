using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TursibBackend.Services.Control;

namespace TursibBackend.Controllers
{
    /// <summary>
    /// Live holding control (stage 4C, ADR-013): what was advised and what became of it, for the
    /// dispatcher console. Admin only and read-only; control is switched and tuned by configuration.
    /// </summary>
    [ApiController]
    [Route("api/control")]
    [Authorize(Roles = "Admin")]
    public class ControlController : ControllerBase
    {
        private const int MaxLimit = 500;

        private readonly ControlState _state;

        public ControlController(ControlState state) => _state = state;

        /// <summary>
        /// GET /api/control/advice?routeId=&amp;limit= — newest first. <c>enabled</c> is false (and the list
        /// empty) when control is off.
        /// </summary>
        [HttpGet("advice")]
        public ActionResult<ControlStatusDto> Advice([FromQuery] int? routeId, [FromQuery] int limit = 50) =>
            Ok(new ControlStatusDto(
                _state.Enabled,
                _state.Policy,
                _state.List(routeId, Math.Clamp(limit, 1, MaxLimit)).Select(HoldAdviceDto.From).ToList()));
    }
}
