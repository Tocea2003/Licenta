using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Tursib.Transit.Headways;
using TursibBackend.Data;
using TursibBackend.Hubs;
using TursibBackend.Models;
using TursibBackend.Services;
using TursibBackend.Services.Twin;
using Xunit;
using ContractPosition = Tursib.Contracts.VehiclePosition;

namespace TursibBackend.Tests;

internal static class BunchingTestHelper
{
    /// <summary>Creates a user with the given role and returns a bearer token signed with the factory's JWT key.</summary>
    public static async Task<string> TokenAsync(AuthWebAppFactory factory, string role, string username)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = new User { Username = username, PasswordHash = "x", Role = role };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var appConfig = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var signingConfig = new ConfigurationBuilder()
            .AddConfiguration(appConfig)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = Environment.GetEnvironmentVariable("JWT_KEY") })
            .Build();
        return new JwtService(signingConfig).GenerateToken(user);
    }

    public static HttpClient Client(AuthWebAppFactory factory, string? token = null)
    {
        var client = factory.CreateClient();
        if (token is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static BunchingEvent Event(int routeId, DateTimeOffset start, DateTimeOffset? end, string severity = "bunched") => new()
    {
        Id = Guid.NewGuid(), RouteId = routeId, DirectionId = 0,
        LeaderVehicleId = $"route_{routeId}_bus_0", FollowerVehicleId = $"route_{routeId}_bus_1",
        StartedAt = start.UtcDateTime, EndedAt = end?.UtcDateTime,
        MinRatio = 0.2, MinDistanceM = 90, MaxSeverity = severity
    };

    /// <summary>A second trip on route 7's shape, three minutes after "TWIN".</summary>
    public static void SeedSecondTrip(ApplicationDbContext db)
    {
        if (db.Trips.Any(t => t.TripId == "TWIN2")) return;
        db.Trips.Add(new Trip { TripId = "TWIN2", RouteId = 7, DirectionId = 0, ServiceId = "ALLDAYS", ShapeId = "S7" });
        int[] stops = [700, 701, 702];
        for (var i = stops.Length - 1; i >= 0; i--)
        {
            var time = $"08:{3 + i * 5:00}:00";
            db.StopTimes.Add(new StopTime { TripId = "TWIN2", StopId = stops[i], StopSequence = (i + 1) * 10, ArrivalTime = time, DepartureTime = time });
        }
        db.SaveChanges();
    }
}

public class BunchingEventsEndpointTests : IClassFixture<AuthWebAppFactory>
{
    private readonly AuthWebAppFactory _factory;
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    public BunchingEventsEndpointTests(AuthWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (db.BunchingEvents.Any()) return;
        db.BunchingEvents.AddRange(
            BunchingTestHelper.Event(1, Now.AddHours(-2), Now.AddHours(-1), "warning"),
            BunchingTestHelper.Event(2, Now.AddMinutes(-30), null),
            BunchingTestHelper.Event(1, Now.AddDays(-3), Now.AddDays(-3).AddMinutes(10)));
        db.SaveChanges();
    }

    private async Task<HttpClient> AdminAsync() =>
        BunchingTestHelper.Client(_factory, await BunchingTestHelper.TokenAsync(_factory, "Admin", "bunch-admin-" + Guid.NewGuid()));

    [Fact]
    public async Task Events_RequireAnAdmin()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/bunching/events")).StatusCode);

        var user = BunchingTestHelper.Client(_factory, await BunchingTestHelper.TokenAsync(_factory, "User", "bunch-user-" + Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/bunching/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/bunching/summary")).StatusCode);
    }

    [Fact]
    public async Task Events_DefaultToTheLast24Hours_WithTheContractShape()
    {
        var events = await (await AdminAsync()).GetFromJsonAsync<List<BunchingEventDto>>("/api/bunching/events");

        Assert.NotNull(events);
        Assert.Equal(2, events!.Count);
        // Newest first: the open episode of route 2.
        var open = events[0];
        Assert.Equal(2, open.RouteId);
        Assert.Null(open.EndedAt);
        Assert.Equal("bunched", open.MaxSeverity);
        Assert.InRange(open.StartedAt, Now.AddMinutes(-30).ToUnixTimeSeconds() - 1, Now.AddMinutes(-30).ToUnixTimeSeconds() + 1);
        Assert.Equal("route_2_bus_0", open.LeaderVehicleId);
        var closed = events[1];
        Assert.Equal("warning", closed.MaxSeverity);
        Assert.NotNull(closed.EndedAt);
        Assert.Equal(0.2, closed.MinRatio, 6);
        Assert.Equal(90, closed.MinDistanceM, 6);
    }

    [Fact]
    public async Task Events_CanBeFilteredByRoute_AndByWindow_InUnixOrIso()
    {
        var client = await AdminAsync();

        var route1 = await client.GetFromJsonAsync<List<BunchingEventDto>>("/api/bunching/events?routeId=1");
        Assert.Single(route1!);

        var from = Now.AddDays(-4).ToUnixTimeSeconds();
        var to = Now.AddMinutes(1).ToUnixTimeSeconds();
        var wide = await client.GetFromJsonAsync<List<BunchingEventDto>>($"/api/bunching/events?from={from}&to={to}&routeId=1");
        Assert.Equal(2, wide!.Count);

        // The 3-day-old episode alone, with ISO times
        var iso = await client.GetFromJsonAsync<List<BunchingEventDto>>(
            $"/api/bunching/events?from={Now.AddDays(-3).AddHours(-1):yyyy-MM-ddTHH:mm:ssZ}&to={Now.AddDays(-2):yyyy-MM-ddTHH:mm:ssZ}");
        Assert.Single(iso!);
    }

    [Fact]
    public async Task Events_RejectWindowsOverSevenDays_AndBadInput()
    {
        var client = await AdminAsync();
        var to = Now.ToUnixTimeSeconds();

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync($"/api/bunching/events?from={to - 8 * 86400}&to={to}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/bunching/events?from={to - 7 * 86400}&to={to}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/bunching/events?from={to}&to={to - 60}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/bunching/events?from=yesterday")).StatusCode);
    }

    [Fact]
    public async Task Summary_CountsEpisodesAndOpenOnesPerRoute()
    {
        var client = await AdminAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // A fixed, quiet day: 2 episodes on route 5 (one open), 1 on route 6
            db.BunchingEvents.AddRange(
                BunchingTestHelper.Event(5, new DateTimeOffset(2026, 3, 4, 10, 0, 0, TimeSpan.FromHours(2)), new DateTimeOffset(2026, 3, 4, 10, 5, 0, TimeSpan.FromHours(2))),
                BunchingTestHelper.Event(5, new DateTimeOffset(2026, 3, 4, 17, 0, 0, TimeSpan.FromHours(2)), null),
                BunchingTestHelper.Event(6, new DateTimeOffset(2026, 3, 4, 8, 0, 0, TimeSpan.FromHours(2)), null),
                BunchingTestHelper.Event(5, new DateTimeOffset(2026, 3, 5, 0, 30, 0, TimeSpan.FromHours(2)), null)); // next local day
            await db.SaveChangesAsync();
        }

        var summary = await client.GetFromJsonAsync<List<BunchingSummaryDto>>("/api/bunching/summary?date=2026-03-04");

        Assert.Equal([new BunchingSummaryDto(5, 2, 1), new BunchingSummaryDto(6, 1, 1)], summary);
        Assert.Empty((await client.GetFromJsonAsync<List<BunchingSummaryDto>>("/api/bunching/summary?date=2026-03-01"))!);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/bunching/summary?date=04-03-2026")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/bunching/summary")).StatusCode);
    }
}

public class BunchingRecorderTests
{
    private static (BunchingRecorder Recorder, IServiceProvider Services) Create(bool withDb = true)
    {
        var services = new ServiceCollection();
        if (withDb)
        {
            var name = Guid.NewGuid().ToString();
            services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(name));
        }
        var sp = services.BuildServiceProvider();
        return (new BunchingRecorder(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<BunchingRecorder>.Instance), sp);
    }

    private static BunchingEpisode Episode(long? ended = null, double minRatio = 0.3, BunchingSeverity sev = BunchingSeverity.Warning) =>
        new(Guid.Parse("11111111-1111-1111-1111-111111111111"), 7, 0, "lead", "tail", 1_800_000_000, ended, minRatio, 120, sev);

    [Fact]
    public async Task OpenedEpisode_IsInserted_AndTheClosedOneUpdatesTheSameRow()
    {
        var (recorder, sp) = Create();

        Assert.True(await recorder.SaveAsync(Episode()));
        Assert.True(await recorder.SaveAsync(Episode(ended: 1_800_000_300, minRatio: 0.1, sev: BunchingSeverity.Bunched)));

        using var scope = sp.CreateScope();
        var row = Assert.Single(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().BunchingEvents.ToListAsync());
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_800_000_300).UtcDateTime, row.EndedAt);
        Assert.Equal(0.1, row.MinRatio);
        Assert.Equal("bunched", row.MaxSeverity);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000).UtcDateTime, row.StartedAt);
    }

    [Fact]
    public async Task ADatabaseFailure_IsSwallowed()
    {
        var (recorder, _) = Create(withDb: false);   // resolving the DbContext throws

        Assert.False(await recorder.SaveAsync(Episode()));
    }
}

/// <summary>The twin loop evaluates headways every second here, so the test does not wait 20 s.</summary>
public class BunchingWebAppFactory : TwinWebAppFactory
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Twin:EvaluateEverySec", "1");
        builder.UseSetting("Twin:BunchingEvaluateEverySec", "1");
    }
}

public class BunchingPipelineTests : IClassFixture<BunchingWebAppFactory>
{
    private readonly BunchingWebAppFactory _factory;

    public BunchingPipelineTests(BunchingWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TwinTestHelper.SeedAlwaysOn(db);
        BunchingTestHelper.SeedSecondTrip(db);
        factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();
    }

    [Fact]
    public async Task TwoMatchedVehiclesCloseTogether_ProduceAPersistedEpisode_AMessage_AndAHeadwayRow()
    {
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, VehiclesHub.Path), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        var message = new TaskCompletionSource<BunchingMessageDto>();
        connection.On<BunchingMessageDto>(VehiclesHub.BunchingMessage, m => message.TrySetResult(m));
        await connection.StartAsync();
        await connection.InvokeAsync("WatchRoute", 7);

        // Two buses on route 7, ~55 m apart (45.7650 and 45.7655 on a north-running shape).
        var queue = _factory.Services.GetRequiredService<TwinQueue>();
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        queue.TryEnqueue(new ContractPosition
        {
            VehicleId = "route_7_bus_0", RouteId = 7, DirectionId = 0, TripId = "TWIN",
            Latitude = 45.7655, Longitude = 24.130, Speed = 20, Heading = 0, Timestamp = now
        });
        queue.TryEnqueue(new ContractPosition
        {
            VehicleId = "route_7_bus_1", RouteId = 7, DirectionId = 0, TripId = "TWIN2",
            Latitude = 45.7650, Longitude = 24.130, Speed = 20, Heading = 0, Timestamp = now
        });

        var msg = await message.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(7, msg.RouteId);
        Assert.False(msg.Closed);
        Assert.Null(msg.EndedAt);
        Assert.Equal("bunched", msg.MaxSeverity);
        Assert.Equal("route_7_bus_0", msg.LeaderVehicleId);   // further north
        Assert.Equal("route_7_bus_1", msg.FollowerVehicleId);
        Assert.InRange(msg.MinDistanceM, 30, 100);

        // Persisted
        BunchingEvent? row = null;
        for (var i = 0; i < 40 && row is null; i++)
        {
            using var scope = _factory.Services.CreateScope();
            row = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .BunchingEvents.FirstOrDefaultAsync(e => e.Id == msg.Id);
            if (row is null) await Task.Delay(250);
        }
        Assert.NotNull(row);
        Assert.Equal(7, row!.RouteId);
        Assert.Null(row.EndedAt);

        // The public headway endpoint sees the same pair
        var headways = await _factory.CreateClient().GetFromJsonAsync<RouteHeadwaysDto>("/api/twin/routes/7/headways?directionId=0");
        Assert.NotNull(headways);
        Assert.Equal(7, headways!.RouteId);
        Assert.Equal(0, headways.DirectionId);
        var sample = Assert.Single(headways.Samples);
        Assert.Equal("bunched", sample.Severity);
        Assert.Equal("TWIN", sample.LeaderTripId);
        Assert.Equal("TWIN2", sample.FollowerTripId);
        Assert.InRange(sample.DistanceHeadwayM, 30, 100);
        Assert.Equal(1, headways.Stats.Count);
    }
}

public class HeadwayStatsDtoTests
{
    private static HeadwaySample Sample(string leader, double? timeSec) =>
        new(7, 0, leader, "f-" + leader, "T1", "T2", 900, timeSec, 600, timeSec / 600, 1_800_000_000);

    [Fact]
    public void Cv_NeedsAtLeastTwoTimeHeadways()
    {
        var one = RouteHeadwaysDto.From(7, 0, 0, [Sample("a", 160), Sample("b", null)], new BunchingOptions()).Stats;
        Assert.Equal(160, one.MeanHeadwaySec);
        Assert.Null(one.Cv);

        var two = RouteHeadwaysDto.From(7, 0, 0, [Sample("a", 300), Sample("b", 900)], new BunchingOptions()).Stats;
        Assert.Equal(0.5, two.Cv);
    }
}

/// <summary>The headway endpoint answers (empty), not 500, when the twin is off.</summary>
public class HeadwaysDisabledTests : IClassFixture<AuthWebAppFactory>
{
    private readonly AuthWebAppFactory _factory;

    public HeadwaysDisabledTests(AuthWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Headways_AreEmpty_WhenTwinIsOff()
    {
        var body = await _factory.CreateClient().GetFromJsonAsync<RouteHeadwaysDto>("/api/twin/routes/12/headways");

        Assert.NotNull(body);
        Assert.Equal(12, body!.RouteId);
        Assert.Null(body.DirectionId);
        Assert.Empty(body.Samples);
        Assert.Equal(0, body.Stats.Count);
        Assert.Null(body.Stats.MeanHeadwaySec);
        Assert.Null(body.Stats.Cv);
        Assert.Null(body.Stats.MeanWaitSec);
    }
}

public class BunchingOrphanReconciliationTests
{
    private static readonly DateTimeOffset Boot = DateTimeOffset.FromUnixTimeSeconds(1_800_001_000);

    private static (BunchingRecorder Recorder, IServiceProvider Services) Create()
    {
        var services = new ServiceCollection();
        var name = Guid.NewGuid().ToString();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(name));
        var sp = services.BuildServiceProvider();
        return (new BunchingRecorder(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<BunchingRecorder>.Instance), sp);
    }

    private static BunchingEvent Row(DateTimeOffset start, DateTimeOffset? end = null, string leader = "lead", string follower = "tail") => new()
    {
        Id = Guid.NewGuid(), RouteId = 7, DirectionId = 0, LeaderVehicleId = leader, FollowerVehicleId = follower,
        StartedAt = start.UtcDateTime, EndedAt = end?.UtcDateTime, MinRatio = 0.2, MinDistanceM = 50, MaxSeverity = "bunched"
    };

    private static VehiclePositionRecord Position(string vehicle, DateTimeOffset at) => new()
    {
        VehicleId = vehicle, RouteId = 7, RecordedAt = at.UtcDateTime
    };

    private static async Task<List<BunchingEvent>> Rows(IServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().BunchingEvents.AsNoTracking().OrderBy(b => b.StartedAt).ToListAsync();
    }

    [Fact]
    public async Task OpenRow_IsClosedAtTheLastSampledPositionOfEitherVehicle()
    {
        var (recorder, sp) = Create();
        var start = Boot.AddMinutes(-30);
        var open = Row(start);
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.BunchingEvents.Add(open);
            db.VehiclePositionHistory.AddRange(
                Position("lead", start.AddMinutes(-5)),     // before the episode: not evidence
                Position("lead", start.AddMinutes(4)),
                Position("tail", start.AddMinutes(9)),      // the latest sample of either vehicle
                Position("other", start.AddMinutes(20)),    // another vehicle: not evidence
                Position("tail", Boot.AddMinutes(5)));      // after boot: not evidence
            await db.SaveChangesAsync();
        }

        Assert.Equal(1, await recorder.CloseOrphansAsync(Boot));

        var row = Assert.Single(await Rows(sp));
        Assert.Equal(start.AddMinutes(9).UtcDateTime, row.EndedAt);
    }

    [Fact]
    public async Task OpenRowWithoutAnyEvidence_IsClosedAtItsStart()
    {
        var (recorder, sp) = Create();
        var start = Boot.AddMinutes(-30);
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.BunchingEvents.Add(Row(start));
            await db.SaveChangesAsync();
        }

        Assert.Equal(1, await recorder.CloseOrphansAsync(Boot));
        Assert.Equal(start.UtcDateTime, Assert.Single(await Rows(sp)).EndedAt);
    }

    [Fact]
    public async Task ClosedRows_AndRowsThatStartedAfterBoot_AreUntouched()
    {
        var (recorder, sp) = Create();
        var closedEnd = Boot.AddMinutes(-20);
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.BunchingEvents.Add(Row(Boot.AddMinutes(-40), closedEnd));
            db.BunchingEvents.Add(Row(Boot.AddSeconds(30)));          // opened by this run, after boot
            await db.SaveChangesAsync();
        }

        Assert.Equal(0, await recorder.CloseOrphansAsync(Boot));

        var rows = await Rows(sp);
        Assert.Equal(closedEnd.UtcDateTime, rows[0].EndedAt);
        Assert.Null(rows[1].EndedAt);
    }

    [Fact]
    public async Task ADatabaseFailure_IsSwallowed()
    {
        var sp = new ServiceCollection().BuildServiceProvider();   // no DbContext: resolving it throws
        var recorder = new BunchingRecorder(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<BunchingRecorder>.Instance);

        Assert.Equal(0, await recorder.CloseOrphansAsync(Boot));
    }

    private sealed class HangingRecorder : BunchingRecorder
    {
        public HangingRecorder() : base(new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BunchingRecorder>.Instance) { }

        public override async Task<int> CloseOrphansAsync(DateTimeOffset bootedAt, CancellationToken ct = default)
        {
            await Task.Delay(Timeout.Infinite, ct);   // an unreachable database
            return 0;
        }
    }

    [Fact]
    public async Task StartupReconciliation_IsBoundedInTime_WhenTheDatabaseHangs()
    {
        var service = new BunchingReconciliationService(new HangingRecorder(), NullLogger<BunchingReconciliationService>.Instance)
        {
            Timeout = TimeSpan.FromMilliseconds(200)
        };

        var started = DateTime.UtcNow;
        await service.StartAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));   // returns, does not throw

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3));
        Assert.Equal(TimeSpan.FromSeconds(10), BunchingReconciliationService.DefaultTimeout);
    }

    [Fact]
    public async Task StartupReconciliation_StillHonoursHostShutdown()
    {
        var service = new BunchingReconciliationService(new HangingRecorder(), NullLogger<BunchingReconciliationService>.Instance);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.StartAsync(cts.Token));
    }

    [Fact]
    public void ReconciliationService_IsNotRegistered_WhenThePipelineIsOff()
    {
        using var factory = new AuthWebAppFactory();   // no Kafka: no pipeline, no twin
        Assert.DoesNotContain(factory.Services.GetServices<IHostedService>(), s => s is BunchingReconciliationService or TwinService);
    }

    [Fact]
    public void ReconciliationService_IsRegisteredBeforeTheTwin_WhenTheTwinIsOn()
    {
        using var factory = new TwinWebAppFactory();
        var hosted = factory.Services.GetServices<IHostedService>().ToList();
        var recon = hosted.FindIndex(s => s is BunchingReconciliationService);
        var twin = hosted.FindIndex(s => s is TwinService);
        Assert.True(recon >= 0 && twin > recon);
    }
}

public class BunchingNoTwinFactory : EventPipelineWebAppFactory
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Twin:Enabled", "false");
    }
}

public class BunchingNoTwinTests
{
    [Fact]
    public void ReconciliationService_IsNotRegistered_WhenTheTwinIsDisabled()
    {
        using var factory = new BunchingNoTwinFactory();
        Assert.DoesNotContain(factory.Services.GetServices<IHostedService>(), s => s is BunchingReconciliationService or TwinService);
    }
}

/// <summary>Graceful shutdown closes the episodes the detector still holds open, in the database too.</summary>
public class BunchingShutdownTests : IClassFixture<BunchingWebAppFactory>
{
    private readonly BunchingWebAppFactory _factory;

    public BunchingShutdownTests(BunchingWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TwinTestHelper.SeedAlwaysOn(db);
        BunchingTestHelper.SeedSecondTrip(db);
        factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();
    }

    [Fact]
    public async Task StopAsync_ClosesAnOpenEpisode()
    {
        var queue = _factory.Services.GetRequiredService<TwinQueue>();
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        queue.TryEnqueue(new ContractPosition { VehicleId = "route_7_bus_0", RouteId = 7, DirectionId = 0, TripId = "TWIN",
            Latitude = 45.7655, Longitude = 24.130, Speed = 20, Heading = 0, Timestamp = now });
        queue.TryEnqueue(new ContractPosition { VehicleId = "route_7_bus_1", RouteId = 7, DirectionId = 0, TripId = "TWIN2",
            Latitude = 45.7650, Longitude = 24.130, Speed = 20, Heading = 0, Timestamp = now });

        // One context for the whole test: the host disposes its services once it has stopped.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        BunchingEvent? row = null;
        for (var i = 0; i < 100 && row is null; i++)
        {
            row = await db.BunchingEvents.AsNoTracking().SingleOrDefaultAsync();
            if (row is null) await Task.Delay(250);
        }
        Assert.NotNull(row);
        Assert.Null(row!.EndedAt);

        // Stop the whole host, as a real shutdown does. Stopping only TwinService looks like a crashed
        // background service to the host, which then shuts itself down while the test is still reading.
        await _factory.Services.GetRequiredService<IHost>().StopAsync();

        var closed = await db.BunchingEvents.AsNoTracking().SingleOrDefaultAsync();
        Assert.Equal(row.Id, closed!.Id);
        Assert.NotNull(closed.EndedAt);
        Assert.True(closed.EndedAt >= closed.StartedAt);
    }
}

/// <summary>End to end with the real matcher: two buses on exactly the same spot plus one behind give two headway rows.</summary>
public class CoLocatedVehiclesPipelineTests : IClassFixture<BunchingWebAppFactory>
{
    private readonly BunchingWebAppFactory _factory;

    public CoLocatedVehiclesPipelineTests(BunchingWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TwinTestHelper.SeedAlwaysOn(db);
        BunchingTestHelper.SeedSecondTrip(db);
        factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();
    }

    [Fact]
    public async Task TwoBusesOnTheSameSpotAndOneBehind_GiveTwoSamples_TheFirstAtZeroMetres()
    {
        var queue = _factory.Services.GetRequiredService<TwinQueue>();
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        ContractPosition At(string id, string trip, double lat) => new()
        {
            VehicleId = id, RouteId = 7, DirectionId = 0, TripId = trip,
            Latitude = lat, Longitude = 24.130, Speed = 0, Heading = 0, Timestamp = now
        };
        queue.TryEnqueue(At("route_7_bus_1", "TWIN2", 45.7700));
        queue.TryEnqueue(At("route_7_bus_0", "TWIN", 45.7700));      // identical position
        queue.TryEnqueue(At("route_7_bus_2", "TWIN", 45.7670));

        RouteHeadwaysDto? headways = null;
        for (var i = 0; i < 40; i++)
        {
            headways = await _factory.CreateClient().GetFromJsonAsync<RouteHeadwaysDto>("/api/twin/routes/7/headways?directionId=0");
            if (headways!.Samples.Count >= 2) break;
            await Task.Delay(250);
        }

        Assert.NotNull(headways);
        Assert.Equal(2, headways!.Samples.Count);
        Assert.Equal(("route_7_bus_0", "route_7_bus_1", 0.0), (headways.Samples[0].LeaderVehicleId, headways.Samples[0].FollowerVehicleId, headways.Samples[0].DistanceHeadwayM));
        Assert.Equal("bunched", headways.Samples[0].Severity);
        Assert.Equal("route_7_bus_1", headways.Samples[1].LeaderVehicleId);
        Assert.Equal("route_7_bus_2", headways.Samples[1].FollowerVehicleId);
    }
}
