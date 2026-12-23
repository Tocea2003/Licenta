using System.Collections.Concurrent;
using Tursib.Transit.Network;

namespace TursibBackend.Services.Twin;

/// <summary>
/// The twin's live state: the latest <see cref="VehicleTwin"/> per vehicle and the network of the
/// current service day. Written by the single <see cref="TwinService"/> writer, read by the REST
/// controller, the GTFS-RT feeds and the SignalR broadcast — a <see cref="ConcurrentDictionary{TKey,TValue}"/>
/// makes those reads safe. Always registered (like <see cref="Events.LiveVehicleState"/>), so the
/// read endpoints return empty instead of failing when the twin is off.
/// </summary>
public sealed class NetworkState
{
    private readonly ConcurrentDictionary<string, VehicleTwin> _twins = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _changed = new(StringComparer.Ordinal);

    private volatile TransitNetwork? _network;
    private volatile TransitNetwork? _previous;

    public int Count => _twins.Count;

    /// <summary>The network of the service day the twin is currently tracking, or null when none is loaded.</summary>
    public TransitNetwork? Network => _network;

    /// <summary>
    /// Sets the active network (the twin reloads it when the service day changes) and, just after
    /// midnight, the previous day's, for the buses still on its 24:xx trips.
    /// </summary>
    public void SetNetwork(TransitNetwork? network, TransitNetwork? previous = null)
    {
        _previous = previous;
        _network = network;
    }

    /// <summary>The network a twin of service day <paramref name="date"/> was matched on, if still loaded.</summary>
    public TransitNetwork? NetworkFor(DateOnly? date)
    {
        var current = _network;
        if (date is null || current?.ServiceDate == date) return current;
        var previous = _previous;
        return previous?.ServiceDate == date ? previous : null;
    }

    /// <summary>The previous service day's network, only loaded just after midnight.</summary>
    public TransitNetwork? PreviousNetwork => _previous;

    /// <summary>Stores a vehicle's latest twin and marks it changed for the next SignalR push.</summary>
    public void Update(VehicleTwin twin)
    {
        _twins[twin.VehicleId] = twin;
        _changed[twin.VehicleId] = 0;
    }

    public IReadOnlyList<VehicleTwin> Snapshot() => _twins.Values.ToList();

    /// <summary>Vehicles of one route (optionally one direction).</summary>
    public IReadOnlyList<VehicleTwin> ForRoute(int routeId, int? directionId = null) =>
        _twins.Values
            .Where(t => t.RouteId == routeId && (directionId is null || t.DirectionId == directionId))
            .ToList();

    /// <summary>Twins changed since the previous call (each vehicle at most once).</summary>
    public IReadOnlyList<VehicleTwin> DrainChanged()
    {
        var result = new List<VehicleTwin>();
        foreach (var key in _changed.Keys)
        {
            if (_changed.TryRemove(key, out _) && _twins.TryGetValue(key, out var twin))
                result.Add(twin);
        }
        return result;
    }

    /// <summary>
    /// Predicted arrivals at <paramref name="stopId"/>: for every matched vehicle whose trip still
    /// reaches that stop (it has not passed it yet), the scheduled arrival plus the current delay.
    /// </summary>
    public IReadOnlyList<StopPrediction> StopPredictions(int stopId)
    {
        var current = _network;
        if (current is null) return [];

        var result = new List<StopPrediction>();
        foreach (var twin in _twins.Values)
        {
            if (twin.Match is not { } match) continue;
            if (NetworkFor(twin.ServiceDate) is not { } net) continue;
            var dayOffset = (current.ServiceDate.DayNumber - net.ServiceDate.DayNumber) * 86_400;
            if (!net.Patterns.TryGetValue(match.PatternId, out var pattern)) continue;
            if (!net.Trips.TryGetValue(match.TripId, out var trip)) continue;

            // First occurrence of the stop at or after the next stop the vehicle will reach.
            for (var i = match.NextStopIndex; i < pattern.StopCount; i++)
            {
                if (pattern.StopIds[i] != stopId) continue;
                var scheduled = trip.ArrSec[i];
                result.Add(new StopPrediction(
                    twin.VehicleId, match.TripId, match.RouteId, match.DirectionId,
                    stopId, i, scheduled, match.DelaySec, scheduled + match.DelaySec, dayOffset));
                break;
            }
        }
        result.Sort((a, b) => (a.PredictedArrivalSec - a.DayOffsetSec).CompareTo(b.PredictedArrivalSec - b.DayOffsetSec));
        return result;
    }

    /// <summary>Forgets vehicles that stopped reporting; returns their ids so the matcher can drop them too.</summary>
    public IReadOnlyList<string> Prune(DateTimeOffset now, TimeSpan maxAge)
    {
        var cutoff = (now - maxAge).ToUnixTimeSeconds();
        var removed = new List<string>();
        foreach (var (id, twin) in _twins)
        {
            if (twin.UnixTime < cutoff && _twins.TryRemove(new KeyValuePair<string, VehicleTwin>(id, twin)))
            {
                _changed.TryRemove(id, out _);
                removed.Add(id);
            }
        }
        return removed;
    }
}
