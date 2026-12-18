namespace Tursib.Transit.Simulation;

/// <summary>
/// Hands out vehicle ids of the form <c>route_{routeId}_bus_{k}</c> (the prefix the frontend
/// and the Firebase keys require), reusing the lowest free index per route. A trip takes an
/// index when its vehicle starts running and releases it when the vehicle finishes, so a route
/// with many trips over the day still uses only as many ids as there are buses on the road at
/// once — a realistic fleet size rather than one id per trip.
/// </summary>
public sealed class VehicleIdPool
{
    private readonly Dictionary<int, SortedSet<int>> _free = new();
    private readonly Dictionary<int, int> _next = new();

    /// <summary>The lowest free index for the route, as <c>route_{routeId}_bus_{k}</c>.</summary>
    public string Acquire(int routeId)
    {
        int index;
        if (_free.TryGetValue(routeId, out var free) && free.Count > 0)
        {
            index = free.Min;
            free.Remove(index);
        }
        else
        {
            index = _next.GetValueOrDefault(routeId);
            _next[routeId] = index + 1;
        }
        return $"route_{routeId}_bus_{index}";
    }

    /// <summary>Returns an id to the pool so a later trip on the same route can reuse its index.</summary>
    public void Release(int routeId, string vehicleId)
    {
        var index = IndexOf(vehicleId);
        if (index < 0) return;
        if (!_free.TryGetValue(routeId, out var free))
            _free[routeId] = free = new SortedSet<int>();
        free.Add(index);
    }

    /// <summary>The bus index encoded in an id, or -1 when it is not <c>route_{id}_bus_{k}</c>.</summary>
    public static int IndexOf(string vehicleId)
    {
        if (vehicleId is null) return -1;
        var marker = vehicleId.LastIndexOf("_bus_", StringComparison.Ordinal);
        if (marker < 0) return -1;
        return int.TryParse(vehicleId.AsSpan(marker + 5), out var index) ? index : -1;
    }
}
