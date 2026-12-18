using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace TursibBackend.Services;

/// <summary>
/// Ties every cached piece of reference data (routes, stations, shapes, schedules,
/// routing graphs) to one change token, so a single <see cref="Invalidate"/> after an
/// admin edit or a GTFS import evicts all of it instead of waiting for the TTL.
/// </summary>
public sealed class ReferenceDataCache
{
    private CancellationTokenSource _cts = new();

    /// <summary>Entry options with an absolute TTL that also expire on <see cref="Invalidate"/>.</summary>
    public MemoryCacheEntryOptions EntryOptions(TimeSpan ttl) =>
        new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(ttl)
            .AddExpirationToken(new CancellationChangeToken(Volatile.Read(ref _cts).Token));

    /// <summary>
    /// Fires on the next <see cref="Invalidate"/>. For caches that do not live in
    /// <see cref="IMemoryCache"/> (e.g. the per-day transit networks): read it before loading
    /// and drop the result once <see cref="IChangeToken.HasChanged"/> is true.
    /// </summary>
    public IChangeToken ChangeToken => new CancellationChangeToken(Volatile.Read(ref _cts).Token);

    /// <summary>Evicts every entry created with <see cref="EntryOptions"/> so far.</summary>
    public void Invalidate()
    {
        // The old source is not disposed: a concurrent EntryOptions call may still read its Token.
        var previous = Interlocked.Exchange(ref _cts, new CancellationTokenSource());
        previous.Cancel();
    }
}
