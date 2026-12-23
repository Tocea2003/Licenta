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

/// <summary>The station timetable around midnight: trips of yesterday and tomorrow that matter today.</summary>
public class StationScheduleMidnightTests
{
    private static readonly DateOnly Today = ServiceClock.Bucharest().At(DateTimeOffset.UtcNow).Date;

    private static string Day(int offset) => Today.AddDays(offset).ToString("yyyy-MM-dd");

    /// <summary>One service per day (yesterday, today, tomorrow), each with its own times at station 1.</summary>
    private static ApplicationDbContext Db(params (int Day, string Time)[] stopTimes)
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Stations.Add(new Station { Id = 1, Name = "A" });
        db.Routes.Add(new TursibBackend.Models.Route { Id = 1, RouteNumber = "1", Name = "Linia 1" });
        var i = 0;
        foreach (var (day, time) in stopTimes)
        {
            var tripId = $"t{i++}";
            db.Trips.Add(new Trip { TripId = tripId, RouteId = 1, ServiceId = $"day{day}" });
            db.StopTimes.Add(new StopTime { TripId = tripId, StopId = 1, ArrivalTime = time, DepartureTime = time });
        }
        foreach (var day in stopTimes.Select(s => s.Day).Distinct())
            db.ServiceCalendarDates.Add(new ServiceCalendarDate
            { ServiceId = $"day{day}", Date = Day(day), ExceptionType = ServiceCalendarDate.ServiceAdded });
        db.SaveChanges();
        return db;
    }

    private static async Task<List<(string Date, string Time)>> DeparturesAsync(ApplicationDbContext db)
    {
        var controller = new StationsController(db, new MemoryCache(new MemoryCacheOptions()),
            NullLogger<StationsController>.Instance, new ReferenceDataCache(), ServiceClock.Bucharest());
        var result = (await controller.GetStationSchedule(1)).Result;
        var entries = Assert.IsAssignableFrom<IEnumerable<StationScheduleEntry>>(Assert.IsType<OkObjectResult>(result).Value);
        return entries.Select(e => (e.ServiceDate, e.DepartureTime)).Order().ToList();
    }

    [Fact]
    public async Task IncludesYesterdaysTripsThatLeaveAfterMidnight()
    {
        using var db = Db((-1, "23:50:00"), (-1, "24:10:00"), (0, "08:00:00"), (0, "24:20:00"));

        Assert.Equal(
            new[] { (Day(-1), "24:10:00"), (Day(0), "08:00:00"), (Day(0), "24:20:00") },
            await DeparturesAsync(db));
    }

    [Fact]
    public async Task IncludesTomorrowsFirstTripsButNotItsWholeDay()
    {
        using var db = Db((0, "23:30:00"), (1, "00:15:00"), (1, "08:00:00"));

        Assert.Equal(new[] { (Day(0), "23:30:00"), (Day(1), "00:15:00") }, await DeparturesAsync(db));
    }

    [Fact]
    public async Task NoServiceToday_StillListsYesterdaysTail()
    {
        using var db = Db((-1, "24:10:00"));
        db.ServiceCalendars.Add(new ServiceCalendar { ServiceId = "other", StartDate = Day(-30), EndDate = Day(30) });
        db.SaveChanges();

        Assert.Equal(new[] { (Day(-1), "24:10:00") }, await DeparturesAsync(db));
    }

    [Fact]
    public async Task NoServiceAtAll_IsAnEmptyList()
    {
        using var db = Db((5, "08:00:00"));
        db.ServiceCalendars.Add(new ServiceCalendar { ServiceId = "other", StartDate = Day(-30), EndDate = Day(30) });
        db.SaveChanges();

        Assert.Empty(await DeparturesAsync(db));
    }
}
