using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TransitRealtime;
using Tursib.Transit.Geometry;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;
using TursibBackend.Data;
using TursibBackend.Hubs;
using TursibBackend.Models;
using TursibBackend.Services;
using TursibBackend.Services.Events;
using TursibBackend.Services.Twin;
using Xunit;
using ContractPosition = Tursib.Contracts.VehiclePosition;
using Route = TursibBackend.Models.Route;

namespace TursibBackend.Tests;

/// <summary>Shared helpers for the twin tests (network + a real match from the matcher).</summary>
internal static class TwinTestHelper
{
    public static TransitNetwork WednesdayNetwork()
    {
        using var db = TransitSeed.NewDb();
        TransitSeed.Seed(db);
        return TransitNetworkLoader.LoadAsync(db, TransitSeed.Wednesday).GetAwaiter().GetResult()!;
    }

    /// <summary>An observation ~halfway between A and B on shape S1, declaring trip T0800.</summary>
    public static VehicleObservation OnT0800(string vehicleId = "route_1_bus_0", long unix = 1_800_000_000) =>
        new(vehicleId, 1, 0, "T0800", new GeoPoint(45.765, 24.130), HeadingDeg: 0, SpeedKmh: 20, unix);

    public static ContractPosition PositionFor(VehicleObservation obs) => new()
    {
        VehicleId = obs.VehicleId, RouteId = obs.RouteId, DirectionId = obs.DirectionId, TripId = obs.DeclaredTripId,
        Latitude = obs.Position.Lat, Longitude = obs.Position.Lon, Speed = obs.SpeedKmh, Heading = 0, Timestamp = obs.UnixTime
    };

    /// <summary>Route 7 / trip "TWIN" on an all-days calendar, so "today" always has a network to match.</summary>
    public static void SeedAlwaysOn(ApplicationDbContext db)
    {
        if (db.Trips.Any(t => t.TripId == "TWIN")) return;

        db.Routes.Add(new Route { Id = 7, RouteNumber = "7", Name = "Route 7" });
        db.Stations.AddRange(
            new Station { Id = 700, Name = "P", Latitude = 45.760, Longitude = 24.130 },
            new Station { Id = 701, Name = "Q", Latitude = 45.770, Longitude = 24.130 },
            new Station { Id = 702, Name = "R", Latitude = 45.780, Longitude = 24.130 });
        for (var i = 0; i <= 22; i++)
            db.ShapePoints.Add(new ShapePoint { ShapeId = "S7", Sequence = i + 1, Latitude = 45.759 + i * 0.001, Longitude = 24.130 });
        db.ServiceCalendars.Add(new ServiceCalendar
        {
            ServiceId = "ALLDAYS", Monday = true, Tuesday = true, Wednesday = true, Thursday = true,
            Friday = true, Saturday = true, Sunday = true, StartDate = "2000-01-01", EndDate = "2099-12-31"
        });
        db.Trips.Add(new Trip { TripId = "TWIN", RouteId = 7, DirectionId = 0, ServiceId = "ALLDAYS", ShapeId = "S7" });
        int[] stops = [700, 701, 702];
        for (var i = stops.Length - 1; i >= 0; i--)
        {
            var time = $"08:{i * 5:00}:00";
            db.StopTimes.Add(new StopTime { TripId = "TWIN", StopId = stops[i], StopSequence = (i + 1) * 10, ArrivalTime = time, DepartureTime = time });
        }
        db.SaveChanges();
    }
}

public class NetworkStateTests
{
    private static NetworkState MatchedState(out TransitNetwork net, out TripMatch match)
    {
        net = TwinTestHelper.WednesdayNetwork();
        var matcher = new TripMatcher(new MatcherOptions());
        var obs = TwinTestHelper.OnT0800();
        match = matcher.Update(obs, net, 8 * 3600 + 120)!;

        var state = new NetworkState();
        state.SetNetwork(net);
        state.Update(new VehicleTwin(TwinTestHelper.PositionFor(obs), match, []));
        return state;
    }

    [Fact]
    public void DeclaredTrip_IsMatched_AndStoredPerRoute()
    {
        var state = MatchedState(out _, out var match);

        Assert.Equal("T0800", match.TripId);
        Assert.Equal(MatchMethod.Declared, match.Method);
        Assert.Equal(101, match.NextStopId);

        var onRoute1 = Assert.Single(state.ForRoute(1));
        Assert.Equal("route_1_bus_0", onRoute1.VehicleId);
        Assert.Empty(state.ForRoute(2));
    }

    [Fact]
    public void StopPredictions_CoverStopsNotYetPassed()
    {
        var state = MatchedState(out _, out _);

        // C (102) is still ahead: scheduled 08:10 = 29400 s.
        var atC = Assert.Single(state.StopPredictions(102));
        Assert.Equal("T0800", atC.TripId);
        Assert.Equal(2, atC.StopIndex);
        Assert.Equal(29400, atC.ScheduledArrivalSec);
        Assert.Equal(29400 + atC.DelaySec, atC.PredictedArrivalSec, 3);

        // A (100) is already behind the vehicle → no prediction.
        Assert.Empty(state.StopPredictions(100));
    }

    [Fact]
    public void DrainChanged_ReturnsEachChangedVehicleOnce()
    {
        var state = MatchedState(out _, out _);
        Assert.Single(state.DrainChanged());
        Assert.Empty(state.DrainChanged());
    }

    [Fact]
    public void Prune_RemovesVehiclesThatStoppedReporting()
    {
        var state = new NetworkState();
        var now = DateTimeOffset.FromUnixTimeSeconds(10_000);
        var old = new ContractPosition { VehicleId = "stale", RouteId = 1, Timestamp = 800 };
        state.Update(new VehicleTwin(old, null, []));

        var removed = state.Prune(now, TimeSpan.FromMinutes(2));

        Assert.Equal(["stale"], removed);
        Assert.Empty(state.Snapshot());
    }
}

public class TripUpdatesFeedBuilderTests
{
    private static VehicleTwin MatchedTwin()
    {
        var net = TwinTestHelper.WednesdayNetwork();
        var matcher = new TripMatcher(new MatcherOptions());
        var obs = TwinTestHelper.OnT0800();
        var match = matcher.Update(obs, net, 8 * 3600 + 120)!;
        return new VehicleTwin(TwinTestHelper.PositionFor(obs), match, []);
    }

    [Fact]
    public void BuildsTripUpdates_WithTripStartDateAndDelay()
    {
        var net = TwinTestHelper.WednesdayNetwork();
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        var feed = TripUpdatesFeedBuilder.Build([MatchedTwin()], net, now);
        var parsed = FeedMessage.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(feed));

        var entity = Assert.Single(parsed.Entity);
        Assert.Equal("T0800", entity.TripUpdate.Trip.TripId);
        Assert.Equal("20261216", entity.TripUpdate.Trip.StartDate);
        Assert.Equal(TripDescriptor.Types.ScheduleRelationship.Scheduled, entity.TripUpdate.Trip.ScheduleRelationship);
        var stu = Assert.Single(entity.TripUpdate.StopTimeUpdate);
        Assert.Equal("101", stu.StopId);
        Assert.True(stu.Arrival.HasDelay);
    }

    [Fact]
    public void EmptyFeed_WhenNoMatchesOrNoNetwork()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Empty(TripUpdatesFeedBuilder.Build([], TwinTestHelper.WednesdayNetwork(), now).Entity);
        Assert.Empty(TripUpdatesFeedBuilder.Build([MatchedTwin()], network: null, now).Entity);
    }
}

/// <summary>Event pipeline + twin on, but without the Kafka consumer or DB writer; DB seeded all-days.</summary>
public class TwinWebAppFactory : EventPipelineWebAppFactory
{
}

public class TwinServiceTests : IClassFixture<TwinWebAppFactory>
{
    private readonly TwinWebAppFactory _factory;

    public TwinServiceTests(TwinWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        TwinTestHelper.SeedAlwaysOn(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        // Accessing Services starts the host (and TwinService), so the provider may already have
        // cached an empty network for today; drop it so the seeded data is picked up.
        factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();
    }

    private HubConnection Connect() => new HubConnectionBuilder()
        .WithUrl(new Uri(_factory.Server.BaseAddress, VehiclesHub.Path), o =>
        {
            o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
            o.Transports = HttpTransportType.LongPolling;
        })
        .Build();

    [Fact]
    public async Task WatchRoute_ReceivesTwinStateOfThatRoute()
    {
        var state = _factory.Services.GetRequiredService<NetworkState>();

        var twinMsg = new TaskCompletionSource<List<TwinVehicleDto>>();
        await using var connection = Connect();
        connection.On<List<TwinVehicleDto>>(VehiclesHub.TwinMessage, m => twinMsg.TrySetResult(m));

        await connection.StartAsync();
        await connection.InvokeAsync("WatchRoute", 1);

        // Push a matched vehicle on route 1; the broadcast loop should deliver it to the group.
        var net = TwinTestHelper.WednesdayNetwork();
        var matcher = new TripMatcher(new MatcherOptions());
        var obs = TwinTestHelper.OnT0800();
        var match = matcher.Update(obs, net, 8 * 3600 + 120)!;
        state.SetNetwork(net);
        state.Update(new VehicleTwin(
            TwinTestHelper.PositionFor(obs) with { Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() }, match, []));

        var received = await twinMsg.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var v = Assert.Single(received);
        Assert.Equal("route_1_bus_0", v.VehicleId);
        Assert.Equal("T0800", v.TripId);
        Assert.Equal(1, v.RouteId);
    }

    [Fact]
    public async Task DeclaredTrip_FromTheQueue_IsMatchedEndToEnd()
    {
        var queue = _factory.Services.GetRequiredService<TwinQueue>();
        var state = _factory.Services.GetRequiredService<NetworkState>();

        var twinMsg = new TaskCompletionSource<List<TwinVehicleDto>>();
        await using var connection = Connect();
        connection.On<List<TwinVehicleDto>>(VehiclesHub.TwinMessage, m =>
        {
            if (m.Any(v => v.VehicleId == "route_7_bus_0")) twinMsg.TrySetResult(m);
        });

        await connection.StartAsync();
        await connection.InvokeAsync("WatchRoute", 7);

        // A live position on shape S7 declaring the always-on trip "TWIN": the matcher's declared
        // path accepts it on geometry alone, independent of the wall-clock time the test runs at.
        queue.TryEnqueue(new ContractPosition
        {
            VehicleId = "route_7_bus_0", RouteId = 7, DirectionId = 0, TripId = "TWIN",
            Latitude = 45.765, Longitude = 24.130, Speed = 20, Heading = 0,
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        });

        var received = await twinMsg.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var v = Assert.Single(received, x => x.VehicleId == "route_7_bus_0");
        Assert.Equal("TWIN", v.TripId);
        Assert.NotNull(v.DistanceAlongM);

        Assert.Contains(state.Snapshot(), t => t.VehicleId == "route_7_bus_0" && t.Match?.TripId == "TWIN");
    }
}

public class TwinRestTests : IClassFixture<TwinWebAppFactory>
{
    private readonly TwinWebAppFactory _factory;

    public TwinRestTests(TwinWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        TwinTestHelper.SeedAlwaysOn(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();
    }

    [Fact]
    public async Task Vehicles_AndTrajectories_ReflectTheMatchedFleet()
    {
        var queue = _factory.Services.GetRequiredService<TwinQueue>();
        var client = _factory.CreateClient();

        // Feed a matched vehicle through the real pipeline (route 7 is the day's network).
        queue.TryEnqueue(new ContractPosition
        {
            VehicleId = "route_7_bus_0", RouteId = 7, DirectionId = 0, TripId = "TWIN",
            Latitude = 45.765, Longitude = 24.130, Speed = 20, Heading = 0,
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        });

        List<TwinVehicleDto>? vehicles = null;
        for (var i = 0; i < 30 && (vehicles is null || vehicles.Count == 0); i++)
        {
            await Task.Delay(500);
            vehicles = await client.GetFromJsonAsync<List<TwinVehicleDto>>("/api/twin/vehicles?routeId=7");
        }
        Assert.NotNull(vehicles);
        var v = Assert.Single(vehicles!);
        Assert.Equal("TWIN", v.TripId);

        // Trajectories: canonical stops + scheduled lines for the route (the Marey chart data).
        var traj = await client.GetFromJsonAsync<RouteTrajectoriesDto>("/api/twin/routes/7/trajectories?directionId=0");
        Assert.NotNull(traj);
        Assert.NotEmpty(traj!.Stops);
        Assert.NotEmpty(traj.Scheduled);
        Assert.Contains(traj.Vehicles, x => x.VehicleId == "route_7_bus_0");
    }
}

/// <summary>Twin REST and GTFS-RT trip-updates are empty (not 500) when the pipeline is off.</summary>
public class TwinDisabledTests : IClassFixture<AuthWebAppFactory>
{
    private readonly AuthWebAppFactory _factory;

    public TwinDisabledTests(AuthWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Vehicles_AreEmpty_WhenTwinIsOff()
    {
        var vehicles = await _factory.CreateClient().GetFromJsonAsync<List<TwinVehicleDto>>("/api/twin/vehicles");
        Assert.NotNull(vehicles);
        Assert.Empty(vehicles!);
    }

    [Fact]
    public async Task TripUpdatesFeed_IsEmpty_WhenTwinIsOff()
    {
        var pb = await _factory.CreateClient().GetAsync("/gtfs-rt/trip-updates");
        pb.EnsureSuccessStatusCode();
        Assert.Empty(FeedMessage.Parser.ParseFrom(await pb.Content.ReadAsByteArrayAsync()).Entity);
    }
}
