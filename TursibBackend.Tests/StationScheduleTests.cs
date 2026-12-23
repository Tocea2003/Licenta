using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Tursib.Transit.Gtfs;
using TursibBackend.Controllers;
using TursibBackend.Data;
using TursibBackend.Models;
using TursibBackend.Services;
using Xunit;

namespace TursibBackend.Tests;

public class StationScheduleTests
{
    private static readonly DateOnly Today = ServiceClock.Bucharest().At(DateTimeOffset.UtcNow).Date;

    private static ApplicationDbContext Db()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Stations.Add(new Station { Id = 1, Name = "A" });
        db.Routes.Add(new TursibBackend.Models.Route { Id = 1, RouteNumber = "1", Name = "Linia 1" });
        db.Trips.AddRange(
            new Trip { TripId = "today", RouteId = 1, ServiceId = "runs" },
            new Trip { TripId = "other", RouteId = 1, ServiceId = "idle" });
        db.StopTimes.AddRange(
            new StopTime { TripId = "today", StopId = 1, DepartureTime = "08:00:00", ArrivalTime = "08:00:00" },
            new StopTime { TripId = "other", StopId = 1, DepartureTime = "09:00:00", ArrivalTime = "09:00:00" });
        db.SaveChanges();
        return db;
    }

    private static string Day(int offset) => Today.AddDays(offset).ToString("yyyy-MM-dd");

    private static async Task<List<string>> DeparturesAsync(ApplicationDbContext db)
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var controller = new StationsController(db, cache, NullLogger<StationsController>.Instance,
            new ReferenceDataCache(), ServiceClock.Bucharest());
        var result = (await controller.GetStationSchedule(1)).Result;
        var entries = Assert.IsAssignableFrom<IEnumerable<StationScheduleEntry>>(Assert.IsType<OkObjectResult>(result).Value);
        return entries.Select(e => e.DepartureTime).ToList();
    }

    [Fact]
    public async Task Schedule_ListsOnlyTripsRunningToday()
    {
        using var db = Db();
        db.ServiceCalendarDates.Add(new ServiceCalendarDate
        { ServiceId = "runs", Date = Day(0), ExceptionType = ServiceCalendarDate.ServiceAdded });
        db.SaveChanges();

        Assert.Equal(new[] { "08:00:00" }, await DeparturesAsync(db));
    }

    [Fact]
    public async Task Schedule_WithoutCalendarForToday_ListsAllTrips()
    {
        using var db = Db();
        db.ServiceCalendars.Add(new ServiceCalendar { ServiceId = "runs", StartDate = Day(-30), EndDate = Day(-10) });
        db.SaveChanges();

        Assert.Equal(new[] { "08:00:00", "09:00:00" }, await DeparturesAsync(db));
    }
}
