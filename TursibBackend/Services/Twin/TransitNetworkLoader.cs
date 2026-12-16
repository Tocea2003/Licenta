using Microsoft.EntityFrameworkCore;
using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;
using TursibBackend.Data;
using TursibBackend.Services.Gtfs;

namespace TursibBackend.Services.Twin;

/// <summary>
/// Reads the GTFS tables for the trips that run on one date and builds the
/// <see cref="TransitNetwork"/> of that day. LINQ only (works with the InMemory provider).
/// </summary>
public static class TransitNetworkLoader
{
    /// <summary>The network of <paramref name="date"/>, or null when no service runs that day (or there is no calendar).</summary>
    public static async Task<TransitNetwork?> LoadAsync(
        ApplicationDbContext db,
        DateOnly date,
        ICollection<string>? warnings = null,
        CancellationToken ct = default)
    {
        var active = await ServiceCalendarQuery.ActiveServiceIdsAsync(db, date, ct);
        if (active.Count == 0) return null;

        var snapshot = await LoadSnapshotAsync(db, active, ct);
        if (snapshot.Trips.Count == 0) return null;

        var network = TransitNetworkBuilder.Build(snapshot, date, active, warnings);
        return network.Trips.Count == 0 ? null : network;
    }

    /// <summary>Trips of the given services with their stop times, shapes and stops.</summary>
    public static async Task<GtfsSnapshot> LoadSnapshotAsync(ApplicationDbContext db, IReadOnlyCollection<string> serviceIds, CancellationToken ct = default)
    {
        var services = serviceIds.ToList();

        var trips = await db.Trips
            .AsNoTracking()
            .Where(t => t.ServiceId != null && services.Contains(t.ServiceId))
            .Select(t => new { t.TripId, t.RouteId, t.DirectionId, t.ServiceId, t.ShapeId })
            .ToListAsync(ct);

        var stopTimes = await (
            from st in db.StopTimes.AsNoTracking()
            join t in db.Trips.AsNoTracking() on st.TripId equals t.TripId
            where t.ServiceId != null && services.Contains(t.ServiceId)
            select new { st.TripId, st.StopSequence, st.StopId, st.ArrivalTime, st.DepartureTime })
            .ToListAsync(ct);

        var shapeIds = trips
            .Select(t => t.ShapeId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct()
            .ToList();
        var shapePoints = await db.ShapePoints
            .AsNoTracking()
            .Where(p => shapeIds.Contains(p.ShapeId))
            .Select(p => new { p.ShapeId, p.Sequence, p.Latitude, p.Longitude })
            .ToListAsync(ct);

        var stopIds = stopTimes.Select(st => st.StopId).Distinct().ToList();
        var stations = await db.Stations
            .AsNoTracking()
            .Where(s => stopIds.Contains(s.Id))
            .Select(s => new { s.Id, s.Name, s.Latitude, s.Longitude })
            .ToListAsync(ct);

        return new GtfsSnapshot(
            trips.Select(t => new GtfsTripRow(t.TripId, t.RouteId, t.DirectionId ?? 0, t.ServiceId!, t.ShapeId)).ToList(),
            stopTimes.Select(st => new GtfsStopTimeRow(st.TripId, st.StopSequence, st.StopId, st.ArrivalTime, st.DepartureTime)).ToList(),
            shapePoints.Select(p => new GtfsShapePointRow(p.ShapeId, p.Sequence, p.Latitude, p.Longitude)).ToList(),
            stations.Select(s => new StopInfo(s.Id, s.Name ?? string.Empty, new GeoPoint(s.Latitude, s.Longitude))).ToList());
    }
}
