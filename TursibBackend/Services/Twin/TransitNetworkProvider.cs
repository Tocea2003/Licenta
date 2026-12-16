using System.Diagnostics;
using Microsoft.Extensions.Primitives;
using Tursib.Transit.Network;
using TursibBackend.Data;

namespace TursibBackend.Services.Twin;

/// <summary>
/// Builds and caches the <see cref="TransitNetwork"/> per service date (the last
/// <see cref="MaxCachedDays"/> dates asked for). Building takes a few hundred milliseconds
/// on the full Tursib feed, so concurrent callers for the same date share one build.
/// Entries expire after <see cref="Ttl"/> and on <see cref="ReferenceDataCache.Invalidate"/>
/// (GTFS import, admin edits of routes/stations).
/// </summary>
public sealed class TransitNetworkProvider
{
    public const int MaxCachedDays = 2;
    public static readonly TimeSpan Ttl = TimeSpan.FromHours(1);
    private const int MaxLoggedWarnings = 20;

    private readonly IServiceScopeFactory _scopes;
    private readonly ReferenceDataCache _reference;
    private readonly ILogger<TransitNetworkProvider> _logger;
    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private readonly List<Entry> _entries = []; // most recently used first

    private sealed record Entry(DateOnly Date, IChangeToken Token, DateTimeOffset LoadedAt, Task<TransitNetwork?> Load);

    public TransitNetworkProvider(
        IServiceScopeFactory scopes,
        ReferenceDataCache reference,
        ILogger<TransitNetworkProvider> logger,
        TimeProvider? time = null)
    {
        _scopes = scopes;
        _reference = reference;
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The network of <paramref name="date"/>, or null when no service runs that day (no calendar data).</summary>
    public Task<TransitNetwork?> GetAsync(DateOnly date, CancellationToken ct = default)
    {
        Entry entry;
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            _entries.RemoveAll(e => e.Token.HasChanged || now - e.LoadedAt > Ttl || e.Load.IsFaulted || e.Load.IsCanceled);

            var index = _entries.FindIndex(e => e.Date == date);
            if (index >= 0)
            {
                entry = _entries[index];
                _entries.RemoveAt(index);
            }
            else
            {
                // Token taken before loading: an import that finishes mid-build discards the result
                entry = new Entry(date, _reference.ChangeToken, now, Task.Run(() => BuildAsync(date)));
            }

            _entries.Insert(0, entry);
            if (_entries.Count > MaxCachedDays)
                _entries.RemoveRange(MaxCachedDays, _entries.Count - MaxCachedDays);
        }

        // The shared build is not cancelled by one caller giving up
        return entry.Load.WaitAsync(ct);
    }

    private async Task<TransitNetwork?> BuildAsync(DateOnly date)
    {
        var stopwatch = Stopwatch.StartNew();
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var warnings = new List<string>();
        var network = await TransitNetworkLoader.LoadAsync(db, date, warnings);

        if (network is null)
        {
            _logger.LogInformation("No transit network for {Date}: no service runs that day", date);
            return null;
        }

        _logger.LogInformation(
            "Transit network for {Date}: {Trips} trips, {Patterns} patterns, {Shapes} shapes, {Stops} stops in {ElapsedMs} ms ({Warnings} warnings)",
            date, network.Trips.Count, network.Patterns.Count, network.Shapes.Count, network.Stops.Count,
            stopwatch.ElapsedMilliseconds, warnings.Count);
        foreach (var warning in warnings.Take(MaxLoggedWarnings))
            _logger.LogWarning("Transit network {Date}: {Warning}", date, warning);
        if (warnings.Count > MaxLoggedWarnings)
            _logger.LogWarning("Transit network {Date}: {More} more warnings not shown", date, warnings.Count - MaxLoggedWarnings);

        return network;
    }
}
