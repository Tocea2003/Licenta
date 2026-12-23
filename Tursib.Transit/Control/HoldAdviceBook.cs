namespace Tursib.Transit.Control;

/// <summary>Life of one advice: sent to the vehicle, then applied or expired (never applied).</summary>
public enum AdviceState
{
    Sent,
    Applied,
    Expired
}

/// <summary>A holding advice that was issued, and what became of it. Times are unix seconds.</summary>
/// <param name="Reason">Why it expired: a <see cref="HoldRejection"/> value, "timeout" or "publish_failed".</param>
public sealed record HoldAdvice(
    string Id,
    HoldDecision Decision,
    string Policy,
    long IssuedAt,
    long ExpiresAt,
    AdviceState State,
    long StateAt,
    string? Reason = null);

/// <summary>
/// The advices of the live control loop and which visits were already decided (stage 4C). Pure:
/// the caller supplies the time and does the locking.
/// </summary>
public sealed class HoldAdviceBook
{
    public const string Timeout = "timeout";
    public const string PublishFailed = "publish_failed";

    /// <summary>A visit is forgotten after this; a vehicle is back at the same stop only much later.</summary>
    private const long ForgetVisitsAfterSec = 2 * 3600;

    private static readonly HashSet<string> KnownRejections = new(StringComparer.Ordinal)
    {
        HoldRejection.Expired, HoldRejection.StopPassed, HoldRejection.TripMismatch,
        HoldRejection.UnknownVehicle, HoldRejection.InvalidHold, HoldRejection.Superseded
    };

    private readonly int _capacity;
    private readonly long _redecideAfterSec;
    private readonly List<HoldAdvice> _advices = [];   // oldest first
    private readonly Dictionary<(string VehicleId, int StopId), (string TripId, long At)> _visits = new();

    /// <param name="capacity">Advices kept for the console; the oldest are dropped.</param>
    /// <param name="redecideAfterSec">
    /// Time before the same vehicle may be decided again at the same stop under another trip id
    /// (the matcher may correct the trip while the vehicle stands there).
    /// </param>
    public HoldAdviceBook(int capacity = 500, long redecideAfterSec = 600)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
        _redecideAfterSec = redecideAfterSec;
    }

    public bool IsDecided(string vehicleId, string tripId, int stopId, long now) =>
        _visits.TryGetValue((vehicleId, stopId), out var visit)
        && (visit.TripId == tripId || now - visit.At < _redecideAfterSec);

    /// <summary>Remembers the decision; returns the advice when there is something to send.</summary>
    public HoldAdvice? Record(HoldDecision decision, string policy, string id, long now, int ttlSec)
    {
        ArgumentNullException.ThrowIfNull(decision);
        _visits[(decision.VehicleId, decision.StopId)] = (decision.TripId, now);
        if (decision.HoldSec <= 0) return null;

        var advice = new HoldAdvice(id, decision, policy, now, now + ttlSec, AdviceState.Sent, now);
        _advices.Add(advice);
        if (_advices.Count > _capacity) _advices.RemoveRange(0, _advices.Count - _capacity);
        return advice;
    }

    /// <summary>Hold advised (sent or applied) to a vehicle at a stop on a trip; 0 when none.</summary>
    public double AdvisedHoldSec(string vehicleId, string tripId, int stopId)
    {
        for (var i = _advices.Count - 1; i >= 0; i--)
        {
            var d = _advices[i].Decision;
            if (d.StopId == stopId && d.VehicleId == vehicleId && d.TripId == tripId)
                return _advices[i].State == AdviceState.Expired ? 0 : d.HoldSec;
        }
        return 0;
    }

    /// <summary>
    /// The vehicle's answer. Returns the advice when its state changed, else null (unknown id,
    /// another vehicle, repeated or late answer). "Applied" also corrects an advice that had only
    /// timed out: the vehicle knows better than the clock.
    /// </summary>
    public HoldAdvice? Acknowledge(string id, string vehicleId, bool applied, string? reason, long now)
    {
        var i = IndexOf(id);
        if (i < 0 || _advices[i].Decision.VehicleId != vehicleId) return null;
        var advice = _advices[i];

        var open = advice.State == AdviceState.Sent;
        if (!open && !(applied && advice is { State: AdviceState.Expired, Reason: Timeout })) return null;

        // The reason comes over an unauthenticated broker: keep only the known values.
        var why = applied ? null : reason is not null && KnownRejections.Contains(reason) ? reason : HoldRejection.Expired;
        return _advices[i] = advice with
        {
            State = applied ? AdviceState.Applied : AdviceState.Expired,
            StateAt = now,
            Reason = why
        };
    }

    /// <summary>The command could not even be sent.</summary>
    public HoldAdvice? Fail(string id, long now)
    {
        var i = IndexOf(id);
        if (i < 0 || _advices[i].State != AdviceState.Sent) return null;
        return _advices[i] = _advices[i] with { State = AdviceState.Expired, StateAt = now, Reason = PublishFailed };
    }

    /// <summary>
    /// Expires advices nobody answered within their lifetime plus <paramref name="graceSec"/> (for an
    /// answer still on its way), and forgets old visits.
    /// </summary>
    public IReadOnlyList<HoldAdvice> ExpireOverdue(long now, int graceSec)
    {
        var expired = new List<HoldAdvice>();
        for (var i = 0; i < _advices.Count; i++)
        {
            if (_advices[i].State != AdviceState.Sent || now <= _advices[i].ExpiresAt + graceSec) continue;
            _advices[i] = _advices[i] with { State = AdviceState.Expired, StateAt = now, Reason = Timeout };
            expired.Add(_advices[i]);
        }

        foreach (var (key, visit) in _visits)
            if (now - visit.At > ForgetVisitsAfterSec) _visits.Remove(key);
        return expired;
    }

    public HoldAdvice? Find(string id)
    {
        var i = IndexOf(id);
        return i < 0 ? null : _advices[i];
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<HoldAdvice> List(int? routeId = null, int limit = 100)
    {
        var result = new List<HoldAdvice>();
        for (var i = _advices.Count - 1; i >= 0 && result.Count < limit; i--)
            if (routeId is null || _advices[i].Decision.RouteId == routeId)
                result.Add(_advices[i]);
        return result;
    }

    private int IndexOf(string id) => _advices.FindLastIndex(a => a.Id == id);
}
