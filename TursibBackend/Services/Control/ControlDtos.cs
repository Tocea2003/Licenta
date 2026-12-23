using Tursib.Transit.Control;

namespace TursibBackend.Services.Control;

/// <summary>One holding advice (GET /api/control/advice and the SignalR "control" message).</summary>
public sealed record HoldAdviceDto(
    string Id,
    int RouteId,
    int DirectionId,
    string VehicleId,
    string TripId,
    int StopId,
    string StopName,
    int HoldSec,
    double ForwardHeadwaySec,
    double ScheduledHeadwaySec,
    string Policy,
    long IssuedAt,
    long ExpiresAt,
    string State,
    long StateAt,
    string? Reason)
{
    public static HoldAdviceDto From(HoldAdvice a) => new(
        a.Id, a.Decision.RouteId, a.Decision.DirectionId, a.Decision.VehicleId, a.Decision.TripId,
        a.Decision.StopId, a.Decision.StopName, a.Decision.HoldSec,
        Math.Round(a.Decision.ForwardHeadwaySec, 1), Math.Round(a.Decision.ScheduledHeadwaySec, 1),
        a.Policy, a.IssuedAt, a.ExpiresAt, a.State.ToString().ToLowerInvariant(), a.StateAt, a.Reason);
}

/// <summary>Answer of GET /api/control/advice.</summary>
public sealed record ControlStatusDto(bool Enabled, string? Policy, IReadOnlyList<HoldAdviceDto> Advice);
