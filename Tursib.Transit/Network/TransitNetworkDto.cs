using System.Globalization;
using Tursib.Transit.Geometry;

namespace Tursib.Transit.Network;

/// <summary>
/// Compact JSON form of a <see cref="TransitNetwork"/> (GET /api/twin/network), from which
/// another process (the simulator) rebuilds the same network with
/// <see cref="TransitNetwork.FromDto"/> without access to the database. Stop distances
/// travel with the patterns, so nothing is re-projected on the receiving side.
/// </summary>
public sealed record TransitNetworkDto
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>yyyy-MM-dd</summary>
    public required string ServiceDate { get; init; }

    public required IReadOnlyList<StopDto> Stops { get; init; }

    public required IReadOnlyList<ShapeDto> Shapes { get; init; }

    public required IReadOnlyList<PatternDto> Patterns { get; init; }

    public required IReadOnlyList<TripDto> Trips { get; init; }
}

public sealed record StopDto(int Id, string Name, double Lat, double Lon);

/// <summary>A shape as a flat [lat0, lon0, lat1, lon1, ...] array.</summary>
public sealed record ShapeDto(string Id, double[] Coords);

public sealed record PatternDto(string Id, int RouteId, int DirectionId, string ShapeId, int[] StopIds, double[] StopDistM);

/// <summary>Times in seconds since the start of the service day.</summary>
public sealed record TripDto(string Id, int RouteId, int DirectionId, string ServiceId, string PatternId, int[] Arr, int[] Dep);

public sealed partial class TransitNetwork
{
    public TransitNetworkDto ToDto() => new()
    {
        ServiceDate = ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        Stops = Stops.Values
            .OrderBy(s => s.StopId)
            .Select(s => new StopDto(s.StopId, s.Name, s.Position.Lat, s.Position.Lon))
            .ToList(),
        Shapes = Shapes.Values
            .OrderBy(s => s.ShapeId, StringComparer.Ordinal)
            .Select(s =>
            {
                var coords = new double[s.Points.Count * 2];
                for (var i = 0; i < s.Points.Count; i++)
                {
                    coords[2 * i] = s.Points[i].Lat;
                    coords[2 * i + 1] = s.Points[i].Lon;
                }
                return new ShapeDto(s.ShapeId, coords);
            })
            .ToList(),
        Patterns = Patterns.Values
            .OrderBy(p => p.PatternId, StringComparer.Ordinal)
            .Select(p => new PatternDto(p.PatternId, p.RouteId, p.DirectionId, p.ShapeId, p.StopIds, p.StopDistM))
            .ToList(),
        Trips = Trips.Values
            .OrderBy(t => t.RouteId).ThenBy(t => t.DirectionId).ThenBy(t => t.StartSec).ThenBy(t => t.TripId, StringComparer.Ordinal)
            .Select(t => new TripDto(t.TripId, t.RouteId, t.DirectionId, t.ServiceId, t.PatternId, t.ArrSec, t.DepSec))
            .ToList()
    };

    /// <summary>Rebuilds a network from its DTO; throws <see cref="InvalidDataException"/> if it is inconsistent.</summary>
    public static TransitNetwork FromDto(TransitNetworkDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        if (dto.SchemaVersion != TransitNetworkDto.CurrentSchemaVersion)
            throw new InvalidDataException($"Unsupported network schema version {dto.SchemaVersion}.");
        if (!DateOnly.TryParseExact(dto.ServiceDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new InvalidDataException($"Invalid service date '{dto.ServiceDate}'.");

        var stops = dto.Stops.ToDictionary(s => s.Id, s => new StopInfo(s.Id, s.Name, new GeoPoint(s.Lat, s.Lon)));

        var shapes = new Dictionary<string, ShapeGeometry>(StringComparer.Ordinal);
        foreach (var s in dto.Shapes)
        {
            if (s.Coords is null || s.Coords.Length % 2 != 0)
                throw new InvalidDataException($"Shape {s.Id} has an odd number of coordinates.");
            var points = new GeoPoint[s.Coords.Length / 2];
            for (var i = 0; i < points.Length; i++)
                points[i] = new GeoPoint(s.Coords[2 * i], s.Coords[2 * i + 1]);
            try { shapes.Add(s.Id, new ShapeGeometry(s.Id, points)); }
            catch (ArgumentException e) { throw new InvalidDataException($"Shape {s.Id}: {e.Message}", e); }
        }

        var patterns = new Dictionary<string, TripPattern>(StringComparer.Ordinal);
        foreach (var p in dto.Patterns)
        {
            if (!shapes.ContainsKey(p.ShapeId))
                throw new InvalidDataException($"Pattern {p.Id} references unknown shape {p.ShapeId}.");
            if (p.StopIds.Length != p.StopDistM.Length || p.StopIds.Length < 2)
                throw new InvalidDataException($"Pattern {p.Id} has inconsistent stop arrays.");
            foreach (var stopId in p.StopIds)
            {
                if (!stops.ContainsKey(stopId))
                    throw new InvalidDataException($"Pattern {p.Id} references unknown stop {stopId}.");
            }
            patterns.Add(p.Id, new TripPattern(p.Id, p.RouteId, p.DirectionId, p.ShapeId, p.StopIds, p.StopDistM));
        }

        var trips = new Dictionary<string, ScheduledTrip>(StringComparer.Ordinal);
        foreach (var t in dto.Trips)
        {
            if (!patterns.TryGetValue(t.PatternId, out var pattern))
                throw new InvalidDataException($"Trip {t.Id} references unknown pattern {t.PatternId}.");
            if (t.Arr.Length != pattern.StopCount || t.Dep.Length != pattern.StopCount)
                throw new InvalidDataException($"Trip {t.Id} does not have one time per stop of pattern {t.PatternId}.");
            trips.Add(t.Id, new ScheduledTrip(t.Id, t.RouteId, t.DirectionId, t.ServiceId, t.PatternId, t.Arr, t.Dep));
        }

        return new TransitNetwork(date, stops, shapes, patterns, trips);
    }
}
