using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Tursib.Transit.Network;
using TursibBackend.Data;
using TursibBackend.Models;
using TursibBackend.Services;
using TursibBackend.Services.Gtfs;
using TursibBackend.Services.Twin;
using Xunit;
using Route = TursibBackend.Models.Route;

namespace TursibBackend.Tests;

/// <summary>GTFS seed shared by the loader, provider and controller tests.</summary>
internal static class TransitSeed
{
    /// <summary>A Wednesday inside the WEEKDAY calendar.</summary>
    public static readonly DateOnly Wednesday = new(2026, 12, 16);
    /// <summary>A Sunday: no calendar entry runs.</summary>
    public static readonly DateOnly Sunday = new(2026, 12, 20);
    /// <summary>A Wednesday removed by calendar_dates.</summary>
    public static readonly DateOnly Holiday = new(2026, 12, 23);

    /// <summary>
    /// Route 1: A → B → C on shape S1 (weekday trips at 08:00 and 24:10, one Saturday trip),
    /// back C → A without direction_id or shape; route 2: one weekday trip whose shape is missing.
    /// </summary>
    public static void Seed(ApplicationDbContext db)
    {
        db.Routes.AddRange(
            new Route { Id = 1, RouteNumber = "1", Name = "Route 1" },
            new Route { Id = 2, RouteNumber = "2", Name = "Route 2" });
        db.Stations.AddRange(
            new Station { Id = 100, Name = "A", Latitude = 45.760, Longitude = 24.130 },
            new Station { Id = 101, Name = "B", Latitude = 45.770, Longitude = 24.1302 },
            new Station { Id = 102, Name = "C", Latitude = 45.780, Longitude = 24.130 },
            new Station { Id = 999, Name = "Unused", Latitude = 45.700, Longitude = 24.000 });

        // S1: straight north from just south of A to just north of C
        for (var i = 0; i <= 22; i++)
            db.ShapePoints.Add(new ShapePoint { ShapeId = "S1", Sequence = i + 1, Latitude = 45.759 + i * 0.001, Longitude = 24.130 });

        db.ServiceCalendars.AddRange(
            new ServiceCalendar
            {
                ServiceId = "WEEKDAY", Monday = true, Tuesday = true, Wednesday = true, Thursday = true, Friday = true,
                StartDate = "2026-01-01", EndDate = "2026-12-31"
            },
            new ServiceCalendar { ServiceId = "SATURDAY", Saturday = true, StartDate = "2026-01-01", EndDate = "2026-12-31" });
        db.ServiceCalendarDates.Add(new ServiceCalendarDate
        {
            ServiceId = "WEEKDAY", Date = "2026-12-23", ExceptionType = ServiceCalendarDate.ServiceRemoved
        });

        AddTrip(db, "T0800", 1, 0, "WEEKDAY", "S1", "08:00:00", [100, 101, 102]);
        AddTrip(db, "T2410", 1, 0, "WEEKDAY", "S1", "24:10:00", [100, 101, 102]);
        AddTrip(db, "SAT", 1, 0, "SATURDAY", "S1", "09:00:00", [100, 101, 102]);
        AddTrip(db, "BACK", 1, null, "WEEKDAY", null, "08:30:00", [102, 101, 100]);
        AddTrip(db, "R2", 2, 0, "WEEKDAY", "MISSING", "10:00:00", [100, 102]);
        db.SaveChanges();
    }

    private static void AddTrip(ApplicationDbContext db, string tripId, int routeId, int? directionId,
        string serviceId, string? shapeId, string start, int[] stops)
    {
        db.Trips.Add(new Trip { TripId = tripId, RouteId = routeId, DirectionId = directionId, ServiceId = serviceId, ShapeId = shapeId });
        var t = TimeSpan.Parse(start.StartsWith("24") ? "1.00" + start[2..] : start);
        // Inserted last stop first, so the loader has to order by StopSequence
        for (var i = stops.Length - 1; i >= 0; i--)
        {
            var at = t + TimeSpan.FromMinutes(5 * i);
            var time = $"{(int)at.TotalHours:00}:{at.Minutes:00}:{at.Seconds:00}";
            db.StopTimes.Add(new StopTime { TripId = tripId, StopId = stops[i], StopSequence = (i + 1) * 10, ArrivalTime = time, DepartureTime = time });
        }
    }

    public static ApplicationDbContext NewDb(string? name = null) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(name ?? Guid.NewGuid().ToString()).Options);
}

public class TransitNetworkLoaderTests : IDisposable
{
    private readonly ApplicationDbContext _db = TransitSeed.NewDb();

    public TransitNetworkLoaderTests() => TransitSeed.Seed(_db);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task ActiveServiceIds_FollowCalendarAndExceptions()
    {
        Assert.Equal(["WEEKDAY"], await ServiceCalendarQuery.ActiveServiceIdsAsync(_db, TransitSeed.Wednesday));
        Assert.Equal(["SATURDAY"], await ServiceCalendarQuery.ActiveServiceIdsAsync(_db, new DateOnly(2026, 12, 19)));
        Assert.Empty(await ServiceCalendarQuery.ActiveServiceIdsAsync(_db, TransitSeed.Sunday));
        Assert.Empty(await ServiceCalendarQuery.ActiveServiceIdsAsync(_db, TransitSeed.Holiday));
        Assert.Empty(await ServiceCalendarQuery.ActiveServiceIdsAsync(_db, new DateOnly(2027, 1, 6)));
    }

    [Fact]
    public async Task Load_BuildsTheWeekdayNetwork()
    {
        var warnings = new List<string>();

        var net = await TransitNetworkLoader.LoadAsync(_db, TransitSeed.Wednesday, warnings);

        Assert.NotNull(net);
        Assert.Equal(TransitSeed.Wednesday, net!.ServiceDate);
        Assert.Equal(["BACK", "R2", "T0800", "T2410"], net.Trips.Keys.Order());
        Assert.Equal([1, 2], net.RouteIds);
        Assert.Equal([100, 101, 102], net.Stops.Keys.Order());

        var t0800 = net.Trips["T0800"];
        Assert.Equal(8 * 3600, t0800.StartSec);
        Assert.Equal(24 * 3600 + 10 * 60, net.Trips["T2410"].StartSec);
        // BACK has no direction_id, so it counts as direction 0
        Assert.Equal(["T0800", "BACK", "T2410"], net.TripsFor(1, 0).Select(t => t.TripId));
        Assert.Empty(net.TripsFor(1, 1));

        var pattern = net.PatternOf(t0800);
        Assert.Equal("S1", pattern.ShapeId);
        Assert.Equal([100, 101, 102], pattern.StopIds);
        Assert.Equal(111, pattern.StopDistM[0], 2.0);     // A is 0.001° north of the shape start
        Assert.Equal(1223, pattern.StopDistM[1], 3.0);
        Assert.Equal(2335, pattern.StopDistM[2], 3.0);
        Assert.Same(pattern, net.CanonicalPattern(1, 0));

        var back = net.PatternOf(net.Trips["BACK"]);
        Assert.Equal(0, back.DirectionId);
        Assert.StartsWith("stops:", back.ShapeId);
        Assert.StartsWith("stops:", net.PatternOf(net.Trips["R2"]).ShapeId);

        Assert.Contains(warnings, w => w.Contains("no shape_id"));
        Assert.Contains(warnings, w => w.Contains("Shape MISSING"));
    }

    [Fact]
    public async Task Load_ReturnsNull_WhenNoServiceRuns()
    {
        Assert.Null(await TransitNetworkLoader.LoadAsync(_db, TransitSeed.Sunday));
        Assert.Null(await TransitNetworkLoader.LoadAsync(_db, TransitSeed.Holiday));
        using var empty = TransitSeed.NewDb();
        Assert.Null(await TransitNetworkLoader.LoadAsync(empty, TransitSeed.Wednesday));
    }
}

public class TransitNetworkProviderTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly ReferenceDataCache _reference = new();
    private readonly TransitNetworkProvider _provider;

    public TransitNetworkProviderTests()
    {
        var dbName = Guid.NewGuid().ToString();
        _services = new ServiceCollection()
            .AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(dbName))
            .BuildServiceProvider();
        using (var scope = _services.CreateScope())
            TransitSeed.Seed(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());

        _provider = new TransitNetworkProvider(
            _services.GetRequiredService<IServiceScopeFactory>(), _reference, NullLogger<TransitNetworkProvider>.Instance);
    }

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task CachesPerDate_AndInvalidateDropsTheNetworks()
    {
        var first = await _provider.GetAsync(TransitSeed.Wednesday);
        Assert.NotNull(first);
        Assert.Same(first, await _provider.GetAsync(TransitSeed.Wednesday));

        _reference.Invalidate();

        var rebuilt = await _provider.GetAsync(TransitSeed.Wednesday);
        Assert.NotNull(rebuilt);
        Assert.NotSame(first, rebuilt);
    }

    [Fact]
    public async Task KeepsOnlyTheLastTwoDates()
    {
        var wednesday = await _provider.GetAsync(TransitSeed.Wednesday);
        var thursday = await _provider.GetAsync(TransitSeed.Wednesday.AddDays(1));
        Assert.Same(wednesday, await _provider.GetAsync(TransitSeed.Wednesday));

        await _provider.GetAsync(TransitSeed.Wednesday.AddDays(2)); // evicts Thursday (least recently used)

        Assert.Same(wednesday, await _provider.GetAsync(TransitSeed.Wednesday));
        Assert.NotSame(thursday, await _provider.GetAsync(TransitSeed.Wednesday.AddDays(1)));
    }

    [Fact]
    public async Task ReturnsNull_WithoutService()
    {
        Assert.Null(await _provider.GetAsync(TransitSeed.Sunday));
    }
}

public class TwinControllerTests : IClassFixture<AuthWebAppFactory>
{
    private readonly AuthWebAppFactory _factory;

    public TwinControllerTests(AuthWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (!db.Trips.Any(t => t.TripId == "T0800"))
            TransitSeed.Seed(db);
    }

    [Fact]
    public async Task Network_Returns200_WithTheDayNetwork()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/twin/network?date=2026-12-16");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<TransitNetworkDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(dto);
        Assert.Equal("2026-12-16", dto!.ServiceDate);
        Assert.Equal(4, dto.Trips.Count);
        Assert.Contains(dto.Shapes, s => s.Id == "S1");

        // The simulator side: the JSON rebuilds the same network
        var network = TransitNetwork.FromDto(dto);
        Assert.Equal([1, 2], network.RouteIds);
        Assert.Equal(24 * 3600 + 10 * 60, network.Trips["T2410"].StartSec);
    }

    [Fact]
    public async Task Network_Returns404_WhenNoServiceRuns()
    {
        var response = await _factory.CreateClient().GetAsync("/api/twin/network?date=2026-12-20");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Network_Returns400_ForABadDate()
    {
        var response = await _factory.CreateClient().GetAsync("/api/twin/network?date=16.12.2026");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
