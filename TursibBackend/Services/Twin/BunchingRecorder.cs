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
public sealed class BunchingRecorder
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<BunchingRecorder> _logger;

    public BunchingRecorder(IServiceScopeFactory scopes, ILogger<BunchingRecorder> logger)
    {
        _scopes = scopes;
        _logger = logger;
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
