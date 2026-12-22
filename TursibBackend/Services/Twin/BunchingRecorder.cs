using Microsoft.EntityFrameworkCore;
using Tursib.Transit.Headways;
using TursibBackend.Data;
using TursibBackend.Models;

namespace TursibBackend.Services.Twin;

/// <summary>
/// Persists bunching episodes: an opened episode is inserted, a closed one updates the same row
/// (final end time, minima, maximum severity). Episodes are rare, so each is saved directly through
/// its own scoped DbContext. Failures are logged and swallowed — storing history must never stop
/// the twin loop.
/// </summary>
public class BunchingRecorder
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<BunchingRecorder> _logger;

    public BunchingRecorder(IServiceScopeFactory scopes, ILogger<BunchingRecorder> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    /// <summary>
    /// Startup reconciliation: closes every episode that was left open by a previous run (the
    /// in-memory detector forgot it, so nothing else ever would). Only rows that started at or
    /// before <paramref name="bootedAt"/> are touched, so an episode this run opens meanwhile is
    /// safe. The end time is the last evidence the database has: the latest sampled position of
    /// either vehicle (VehiclePositionHistory) after the episode started, capped at
    /// <paramref name="bootedAt"/>; StartedAt when there is none. Returns the number of rows closed;
    /// a database error is logged and swallowed (0).
    /// </summary>
    public virtual async Task<int> CloseOrphansAsync(DateTimeOffset bootedAt, CancellationToken ct = default)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cutoff = bootedAt.UtcDateTime;

            var open = await db.BunchingEvents
                .Where(b => b.EndedAt == null && b.StartedAt <= cutoff)
                .ToListAsync(ct);
            foreach (var row in open)
            {
                var lastSeen = await db.VehiclePositionHistory
                    .Where(h => (h.VehicleId == row.LeaderVehicleId || h.VehicleId == row.FollowerVehicleId)
                                && h.RecordedAt >= row.StartedAt && h.RecordedAt <= cutoff)
                    .MaxAsync(h => (DateTime?)h.RecordedAt, ct);
                row.EndedAt = lastSeen ?? row.StartedAt;
            }
            if (open.Count > 0)
            {
                await db.SaveChangesAsync(ct);
                _logger.LogInformation("Closed {Count} bunching episode(s) left open by a previous run", open.Count);
            }
            return open.Count;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Closing orphaned bunching episodes failed");
            return 0;
        }
    }

    /// <summary>Returns true when the episode was stored.</summary>
    public async Task<bool> SaveAsync(BunchingEpisode episode, CancellationToken ct = default)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var existing = await db.BunchingEvents.FirstOrDefaultAsync(b => b.Id == episode.Id, ct);
            if (existing is null)
            {
                db.BunchingEvents.Add(episode.ToEntity());
            }
            else
            {
                var updated = episode.ToEntity();
                existing.EndedAt = updated.EndedAt;
                existing.MinRatio = updated.MinRatio;
                existing.MinDistanceM = updated.MinDistanceM;
                existing.MaxSeverity = updated.MaxSeverity;
            }
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Saving bunching episode {Id} (route {Route}) failed", episode.Id, episode.RouteId);
            return false;
        }
    }
}
