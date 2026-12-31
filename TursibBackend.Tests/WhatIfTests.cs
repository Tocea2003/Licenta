using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TursibBackend.Controllers;
using TursibBackend.Data;
using TursibBackend.Models;
using TursibBackend.Services;
using Xunit;

namespace TursibBackend.Tests;

/// <summary>What-if scenarios over HTTP, on a line with a trip every 20 minutes and no event pipeline.</summary>
public class WhatIfTests : IClassFixture<AuthWebAppFactory>
{
    private readonly HttpClient _admin;
    private readonly AuthWebAppFactory _factory;

    public WhatIfTests(AuthWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TwinTestHelper.SeedAlwaysOn(db);
        for (var minute = 20; minute <= 180; minute += 20)
        {
            var id = $"EVERY20-{minute}";
            if (db.Trips.Any(t => t.TripId == id)) break;
            db.Trips.Add(new Trip { TripId = id, RouteId = 7, DirectionId = 0, ServiceId = "ALLDAYS", ShapeId = "S7" });
            for (var i = 0; i < 3; i++)
            {
                var time = TimeSpan.FromMinutes(8 * 60 + minute + 5 * i).ToString(@"hh\:mm\:ss");
                db.StopTimes.Add(new StopTime { TripId = id, StopId = 700 + i, StopSequence = (i + 1) * 10, ArrivalTime = time, DepartureTime = time });
            }
        }
        db.SaveChanges();
        factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();

        _admin = BunchingTestHelper.Client(factory, BunchingTestHelper.TokenAsync(factory, "Admin", "whatif-" + Guid.NewGuid()).GetAwaiter().GetResult());
    }

    private static object Body(int? headwaySec = null, int? extraTrips = null, int? closedFrom = null, int? closedTo = null, string to = "11:00", int routeId = 7) =>
        new { routeId, directionId = 0, from = "08:00", to, headwaySec, extraTrips, closedFromStopId = closedFrom, closedToStopId = closedTo, detourSec = closedFrom is null ? (int?)null : 120 };

    [Fact]
    public async Task ANewFrequency_IsComparedWithTheTimetable()
    {
        var response = await _admin.PostAsJsonAsync("/api/whatif", Body(headwaySec: 600));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var r = (await response.Content.ReadFromJsonAsync<WhatIfResultDto>())!;
        Assert.Equal((10, 19), (r.Today.Trips, r.Changed.Trips));
        Assert.True(r.DeltaWaitSec.Mean + r.DeltaWaitSec.Ci95 < 0, $"{r.DeltaWaitSec}");
        Assert.Empty(r.ClosedStops);
    }

    [Fact]
    public async Task AClosure_NamesTheStop_FromTheListOfTheLine()
    {
        var line = (await _admin.GetFromJsonAsync<WhatIfLineDto>("/api/whatif/line?routeId=7&directionId=0"))!;
        Assert.Equal(new[] { "P", "Q", "R" }, line.Stops.Select(s => s.Name));

        var response = await _admin.PostAsJsonAsync("/api/whatif", Body(closedFrom: 701, closedTo: 701));
        // Two stops are left, and waiting is measured only at stops a trip passes: nothing to compare.
        var r = (await response.Content.ReadFromJsonAsync<WhatIfResultDto>())!;
        Assert.Equal("Q", Assert.Single(r.ClosedStops).Name);
        Assert.Null(r.DeltaWaitSec.Mean);
        Assert.True(r.DeltaTripTimeSec.Mean > 60, $"{r.DeltaTripTimeSec}");
    }

    [Fact]
    public async Task BadRequests_AreExplained()
    {
        foreach (var body in new[]
                 {
                     Body(), Body(headwaySec: 30), Body(extraTrips: 31), Body(headwaySec: 600, to: "07:00"), Body(headwaySec: 600, to: "15:00"),
                     Body(headwaySec: 600, routeId: 12345), Body(closedFrom: 700, closedTo: 701), Body(closedFrom: 701),
                 })
        {
            var response = await _admin.PostAsJsonAsync("/api/whatif", body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("message", await response.Content.ReadAsStringAsync());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync("/api/whatif/line?routeId=12345&directionId=0")).StatusCode);
    }

    [Fact]
    public async Task OnlyAdmins_MayRunIt()
    {
        var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/whatif", Body(headwaySec: 600))).StatusCode);
    }
}
