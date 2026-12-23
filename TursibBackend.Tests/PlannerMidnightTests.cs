using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using TursibBackend.Data;
using TursibBackend.Models;
using TursibBackend.Services;
using Xunit;

namespace TursibBackend.Tests;

/// <summary>
/// The schedule planner across midnight and the clock changes. One line A(1) → B(2), ten minutes
/// long, with trips added per test. Every planned time must come from a real trip: a result that
/// starts exactly at the requested time is the estimated fallback.
/// </summary>
public class PlannerMidnightTests : IDisposable
{
    private readonly ApplicationDbContext _db = new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly RouteCalculatorService _sut;

    public PlannerMidnightTests()
    {
        _sut = new RouteCalculatorService(_db, new MemoryCache(new MemoryCacheOptions()), NullLogger<RouteCalculatorService>.Instance);
        _db.Stations.AddRange(
            new Station { Id = 1, Name = "A", Latitude = 45.76, Longitude = 24.13 },
            new Station { Id = 2, Name = "B", Latitude = 45.78, Longitude = 24.13 });
        _db.Routes.Add(new TursibBackend.Models.Route { Id = 1, RouteNumber = "1", Name = "Linia 1" });
        _db.RouteStations.AddRange(
            new RouteStation { Id = 1, RouteId = 1, StationId = 1, Order = 1 },
            new RouteStation { Id = 2, RouteId = 1, StationId = 2, Order = 2 });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    /// <summary>Trips that run only on <paramref name="date"/>, leaving A at the given minute of the service day.</summary>
    private void Trips(string date, params int[] startMinutes)
    {
        var service = $"s{date}";
        _db.ServiceCalendarDates.Add(new ServiceCalendarDate
        { ServiceId = service, Date = date, ExceptionType = ServiceCalendarDate.ServiceAdded });
        foreach (var start in startMinutes)
        {
            var tripId = $"{date}-{start}";
            _db.Trips.Add(new Trip { TripId = tripId, RouteId = 1, ServiceId = service, DirectionId = 0 });
            foreach (var (stop, minute) in new[] { (1, start), (2, start + 10) })
            {
                var time = $"{minute / 60:00}:{minute % 60:00}:00";
                _db.StopTimes.Add(new StopTime
                { TripId = tripId, StopId = stop, StopSequence = stop, ArrivalTime = time, DepartureTime = time });
            }
        }
        _db.SaveChanges();
    }

    private static int At(int hour, int minute) => hour * 60 + minute;

    private static DateTime Wall(string value) => DateTime.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private async Task<CalculatedRoute> DepartAt(string when) =>
        (await _sut.CalculateAlternativeRoutes(1, 2, departureTime: Wall(when)))[0];

    private async Task<CalculatedRoute> ArriveBy(string when) =>
        (await _sut.CalculateAlternativeRoutes(1, 2, arrivalTime: Wall(when))).MaxBy(r => r.ArrivalTime)!;

    [Fact]
    public async Task DepartAt_LateEvening_DoesNotBoardTonightJustToWaitForTheMorningConnection()
    {
        // Linia 2 (B → C) nu mai circulă seara: cine pleacă la 23:00 ar aștepta în B până dimineață
        _db.Stations.Add(new Station { Id = 3, Name = "C", Latitude = 45.80, Longitude = 24.13 });
        _db.Routes.Add(new TursibBackend.Models.Route { Id = 2, RouteNumber = "2", Name = "Linia 2" });
        _db.RouteStations.AddRange(
            new RouteStation { Id = 3, RouteId = 2, StationId = 2, Order = 1 },
            new RouteStation { Id = 4, RouteId = 2, StationId = 3, Order = 2 });
        Trips("2026-12-23", At(23, 0));
        Trips("2026-12-24", At(5, 50));
        _db.Trips.Add(new Trip { TripId = "c", RouteId = 2, ServiceId = "s2026-12-24", DirectionId = 0 });
        _db.StopTimes.AddRange(
            new StopTime { TripId = "c", StopId = 2, StopSequence = 1, ArrivalTime = "06:10:00", DepartureTime = "06:10:00" },
            new StopTime { TripId = "c", StopId = 3, StopSequence = 2, ArrivalTime = "06:20:00", DepartureTime = "06:20:00" });
        _db.SaveChanges();

        var routes = await _sut.CalculateAlternativeRoutes(1, 3, departureTime: Wall("2026-12-23T22:50:00"));

        Assert.Equal(Wall("2026-12-24T05:50:00"), routes[0].DepartureTime);
        Assert.All(routes, r => Assert.Equal(Wall("2026-12-24T06:20:00"), r.ArrivalTime));
        Assert.Single(routes);
    }

    [Fact]
    public async Task DepartAt_WhenTheOnlyConnectionMeansALongWait_StillOffersIt()
    {
        _db.Stations.Add(new Station { Id = 3, Name = "C", Latitude = 45.80, Longitude = 24.13 });
        _db.Routes.Add(new TursibBackend.Models.Route { Id = 2, RouteNumber = "2", Name = "Linia 2" });
        _db.RouteStations.AddRange(
            new RouteStation { Id = 3, RouteId = 2, StationId = 2, Order = 1 },
            new RouteStation { Id = 4, RouteId = 2, StationId = 3, Order = 2 });
        Trips("2026-12-23", At(8, 0));
        _db.Trips.Add(new Trip { TripId = "c", RouteId = 2, ServiceId = "s2026-12-23", DirectionId = 0 });
        _db.StopTimes.AddRange(
            new StopTime { TripId = "c", StopId = 2, StopSequence = 1, ArrivalTime = "14:00:00", DepartureTime = "14:00:00" },
            new StopTime { TripId = "c", StopId = 3, StopSequence = 2, ArrivalTime = "14:10:00", DepartureTime = "14:10:00" });
        _db.SaveChanges();

        var routes = await _sut.CalculateAlternativeRoutes(1, 3, departureTime: Wall("2026-12-23T07:00:00"));

        Assert.Equal(Wall("2026-12-23T14:10:00"), routes[0].ArrivalTime);
    }

    [Fact]
    public async Task DepartAt_JustAfterMidnight_TakesYesterdaysLateTrip()
    {
        Trips("2026-12-22", At(24, 10));
        Trips("2026-12-23", At(8, 0));

        var route = await DepartAt("2026-12-23T00:05:00");

        Assert.Equal(Wall("2026-12-23T00:10:00"), route.DepartureTime);
        Assert.Equal(Wall("2026-12-23T00:20:00"), route.ArrivalTime);
    }

    [Fact]
    public async Task DepartAt_BeforeMidnight_FindsTomorrowsFirstTrip()
    {
        Trips("2026-12-23", At(8, 0));
        Trips("2026-12-24", At(5, 0));

        var route = await DepartAt("2026-12-23T23:55:00");

        Assert.Equal(Wall("2026-12-24T05:00:00"), route.DepartureTime);
    }

    [Fact]
    public async Task ArriveBy_JustAfterMidnight_TakesATripThatLeftBeforeMidnight()
    {
        Trips("2026-12-22", At(23, 55));
        Trips("2026-12-23", At(8, 0));

        var route = await ArriveBy("2026-12-23T00:20:00");

        Assert.Equal(Wall("2026-12-22T23:55:00"), route.DepartureTime);
        Assert.Equal(Wall("2026-12-23T00:05:00"), route.ArrivalTime);
    }

    [Fact]
    public async Task ArriveBy_OnAFrequentLine_OffersTheLatestTripsNotTheFirstOnes()
    {
        // every 10 minutes from 06:00 to 19:50
        Trips("2026-12-23", Enumerable.Range(0, 84).Select(i => At(6, 0) + i * 10).ToArray());

        var routes = await _sut.CalculateAlternativeRoutes(1, 2, arrivalTime: Wall("2026-12-23T18:00:00"));

        Assert.Equal(
            new[] { "17:20", "17:30", "17:40", "17:50", "18:00" },
            routes.Select(r => r.ArrivalTime.ToString("HH:mm")));
    }

    // 2027-03-28: 03:00 becomes 04:00. GTFS counts from noon − 12 h, i.e. 23:00 the evening before.

    [Fact]
    public async Task SpringForward_YesterdaysLateTripKeepsItsClockTime()
    {
        Trips("2027-03-27", At(24, 10));
        Trips("2027-03-28", At(8, 0));

        var route = await DepartAt("2027-03-28T00:05:00");

        Assert.Equal(Wall("2027-03-28T00:10:00"), route.DepartureTime);
    }

    [Fact]
    public async Task SpringForward_ARequestInTheSkippedHourStillPlansFromTheTimetable()
    {
        Trips("2027-03-28", At(5, 0));

        var route = await DepartAt("2027-03-28T03:30:00");

        Assert.Equal(Wall("2027-03-28T05:00:00"), route.DepartureTime);
    }

    // 2026-10-25: 04:00 becomes 03:00; GTFS zero is 01:00 (summer time) that night.

    [Fact]
    public async Task FallBack_YesterdaysVeryLateTripIsAnHourEarlierOnTheClock()
    {
        Trips("2026-10-24", At(27, 30));
        Trips("2026-10-25", At(8, 0));

        var route = await DepartAt("2026-10-25T02:50:00");

        // 27:30 of the 24th is 03:30 summer time, the first of the two 03:30s
        Assert.Equal(Wall("2026-10-25T03:30:00"), route.DepartureTime);
    }

    [Fact]
    public async Task ArriveBy_WhenWalkingIsFastest_LeavesJustInTime()
    {
        // about 110 m from A: no bus goes there, the walk takes 80 seconds
        _db.Stations.Add(new Station { Id = 3, Name = "C", Latitude = 45.761, Longitude = 24.13 });
        _db.SaveChanges();
        Trips("2026-12-23", At(8, 0));

        var route = (await _sut.CalculateAlternativeRoutes(1, 3, arrivalTime: Wall("2026-12-23T12:00:00")))[0];

        Assert.Equal(Wall("2026-12-23T12:00:00"), route.ArrivalTime);
        Assert.InRange(route.DepartureTime, Wall("2026-12-23T11:58:00"), Wall("2026-12-23T11:59:00"));
    }

    [Fact]
    public async Task ATimeSentInUtcIsReadAsTheSibiuClock()
    {
        Trips("2026-12-23", At(8, 0), At(10, 0));

        var routes = await _sut.CalculateAlternativeRoutes(1, 2,
            departureTime: new DateTime(2026, 12, 23, 7, 0, 0, DateTimeKind.Utc)); // 09:00 in Sibiu

        Assert.Equal(Wall("2026-12-23T10:00:00"), routes[0].DepartureTime);
    }
}
