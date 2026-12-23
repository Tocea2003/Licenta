using Tursib.Transit.Simulation;

namespace Tursib.Transit.Control;

/// <summary>A holding command as the vehicle side sees it (the wire format lives in Tursib.Contracts).</summary>
public sealed record HoldRequest(
    string CommandId, string VehicleId, string? TripId, int StopId, int HoldSec, long ExpiresAtUnix);

/// <summary>The final answer to a <see cref="HoldRequest"/>.</summary>
/// <param name="Reason">Null when applied; otherwise one of the constants of <see cref="HoldRejection"/>.</param>
public sealed record HoldOutcome(HoldRequest Request, bool Applied, string? Reason);

/// <summary>Why a command was not applied. A fixed set: it travels to the dispatcher console.</summary>
public static class HoldRejection
{
    public const string Expired = "expired";
    public const string StopPassed = "stop_passed";
    public const string TripMismatch = "trip_mismatch";
    public const string UnknownVehicle = "unknown_vehicle";
    public const string InvalidHold = "invalid_hold";
    public const string Superseded = "superseded";
}

/// <summary>
/// The vehicle side of the live control loop (stage 4C): applies holding commands to a running
/// <see cref="SimulationEngine"/> and reports what became of each. Pure (the caller supplies the
/// clock) and, like the engine, not thread-safe.
/// </summary>
public sealed class HoldCommandExecutor
{
    /// <summary>Longest hold a vehicle accepts, whatever the sender says (the broker is not authenticated).</summary>
    public const int MaxHoldSec = 600;

    private const int RememberedCommands = 2_000;

    private readonly SimulationEngine _engine;
    private readonly bool _requireTripMatch;
    private readonly Dictionary<(string TripId, int StopIndex), HoldRequest> _pending = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Queue<string> _seenOrder = new();

    /// <param name="engine">The running simulation.</param>
    /// <param name="requireTripMatch">
    /// Reject a command computed for another trip than the vehicle is running. Only meaningful when
    /// the vehicle publishes its trip id; otherwise the sender had to guess it.
    /// </param>
    public HoldCommandExecutor(SimulationEngine engine, bool requireTripMatch = true)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _requireTripMatch = requireTripMatch;
    }

    /// <summary>Commands accepted and waiting for the vehicle to reach the stop.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>
    /// Takes one command. Returns the outcomes known right away (a rejection, or a replaced older
    /// command); an accepted command is reported by a later <see cref="Step"/>. A redelivery of a
    /// command already taken is ignored.
    /// </summary>
    public IReadOnlyList<HoldOutcome> Accept(HoldRequest request, long nowUnix)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Remember(request.CommandId)) return [];

        if (request.HoldSec <= 0 || request.HoldSec > MaxHoldSec)
            return [Rejected(request, HoldRejection.InvalidHold)];
        if (nowUnix > request.ExpiresAtUnix)
            return [Rejected(request, HoldRejection.Expired)];

        var vehicle = _engine.Vehicles.FirstOrDefault(v => v.VehicleId == request.VehicleId);
        if (vehicle is null)
            return [Rejected(request, HoldRejection.UnknownVehicle)];
        if (_requireTripMatch && request.TripId is not null && request.TripId != vehicle.TripId)
            return [Rejected(request, HoldRejection.TripMismatch)];

        var ticket = _engine.RequestHold(request.VehicleId, request.StopId, request.HoldSec);
        switch (ticket.Status)
        {
            case ExternalHoldStatus.UnknownVehicle:
                return [Rejected(request, HoldRejection.UnknownVehicle)];
            case ExternalHoldStatus.StopNotAhead:
                return [Rejected(request, HoldRejection.StopPassed)];
        }

        var key = (ticket.TripId!, ticket.StopIndex);
        var outcomes = new List<HoldOutcome>();
        if (_pending.TryGetValue(key, out var older))
            outcomes.Add(Rejected(older, HoldRejection.Superseded));
        _pending[key] = request;

        // Already at the stop: the engine reports it at once.
        outcomes.AddRange(CollectApplied());
        return outcomes;
    }

    /// <summary>
    /// Advances the simulation by <paramref name="dtSec"/> and returns what became of the waiting
    /// commands: expired ones are cancelled before the step, holds applied during it are reported.
    /// </summary>
    public IReadOnlyList<HoldOutcome> Step(double dtSec, long nowUnix)
    {
        var outcomes = new List<HoldOutcome>();
        foreach (var (key, request) in _pending.Where(p => nowUnix > p.Value.ExpiresAtUnix).ToList())
        {
            _engine.CancelHold(key.TripId, key.StopIndex);
            _pending.Remove(key);
            outcomes.Add(Rejected(request, HoldRejection.Expired));
        }

        _engine.Step(dtSec);
        outcomes.AddRange(CollectApplied());

        // A trip that ended without calling at the stop (cannot normally happen): give up on it.
        if (_pending.Count > 0)
        {
            var running = _engine.Vehicles.Select(v => v.TripId).ToHashSet(StringComparer.Ordinal);
            foreach (var (key, request) in _pending.Where(p => !running.Contains(p.Key.TripId)).ToList())
            {
                _engine.CancelHold(key.TripId, key.StopIndex);
                _pending.Remove(key);
                outcomes.Add(Rejected(request, HoldRejection.StopPassed));
            }
        }
        return outcomes;
    }

    private IEnumerable<HoldOutcome> CollectApplied()
    {
        var outcomes = new List<HoldOutcome>();
        foreach (var applied in _engine.DrainAppliedHolds())
        {
            if (_pending.Remove((applied.TripId, applied.StopIndex), out var request))
                outcomes.Add(new HoldOutcome(request, Applied: true, Reason: null));
        }
        return outcomes;
    }

    private bool Remember(string commandId)
    {
        if (!_seen.Add(commandId)) return false;
        _seenOrder.Enqueue(commandId);
        if (_seenOrder.Count > RememberedCommands) _seen.Remove(_seenOrder.Dequeue());
        return true;
    }

    private static HoldOutcome Rejected(HoldRequest request, string reason) => new(request, Applied: false, reason);
}
