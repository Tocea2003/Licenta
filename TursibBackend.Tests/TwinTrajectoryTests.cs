using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TursibBackend.Data;
using TursibBackend.Services;
using TursibBackend.Services.Twin;
using Xunit;
using ContractPosition = Tursib.Contracts.VehiclePosition;

namespace TursibBackend.Tests;

/// <summary>
/// The trajectory ring the running twin keeps per vehicle: what the Marey chart draws and what the
/// observed time headway is computed from. One host per test, because the ring outlives a request.
/// </summary>
public class TwinTrajectoryTests : IDisposable
{
    private readonly BunchingWebAppFactory _factory = new();
    private readonly TwinQueue _queue;
    private readonly NetworkState _state;
    private readonly long _now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public TwinTrajectoryTests()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            TwinTestHelper.SeedAlwaysOn(db);
            BunchingTestHelper.SeedSecondTrip(db);
        }
        _factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();
        _queue = _factory.Services.GetRequiredService<TwinQueue>();
        _state = _factory.Services.GetRequiredService<NetworkState>();
    }

    public void Dispose() => _factory.Dispose();

    /// <summary>Enqueues a position on route 7 (stops P 45.760, Q 45.770, R 45.780), <paramref name="ago"/> seconds old.</summary>
    private void Report(string id, string trip, int ago, double lat, double lon = 24.130) => _queue.TryEnqueue(new ContractPosition
    {
        VehicleId = id, RouteId = 7, DirectionId = 0, TripId = trip,
        Latitude = lat, Longitude = lon, Speed = 20, Heading = 0, Timestamp = _now - ago
    });

    private async Task<VehicleTwin> StoredAsync(string id, int ago = 0)
    {
        for (var i = 0; i < 300; i++)
        {
            if (_state.Snapshot().FirstOrDefault(t => t.VehicleId == id) is { } twin && twin.UnixTime == _now - ago) return twin;
            await Task.Delay(50);
        }
        throw new TimeoutException($"{id} was not stored");
    }

    private async Task<HeadwaySampleDto> OnlyHeadwayAsync()
    {
        var headways = await _factory.CreateClient().GetFromJsonAsync<RouteHeadwaysDto>("/api/twin/routes/7/headways?directionId=0");
        return Assert.Single(headways!.Samples);
    }

    [Fact]
    public async Task Positions_BecomeATrajectory_AndAnObservedTimeHeadway()
    {
        Report("lead", "TWIN", 120, 45.7605);
        Report("lead", "TWIN", 60, 45.7650);
        Report("lead", "TWIN", 58, 45.7652);    // closer than TrajectorySampleSeconds: not sampled
        Report("lead", "TWIN", 0, 45.7700);
        Report("tail", "TWIN2", 0, 45.7650);
        await StoredAsync("tail");

        var body = await _factory.CreateClient().GetFromJsonAsync<RouteTrajectoriesDto>("/api/twin/routes/7/trajectories?directionId=0");
        var points = body!.Vehicles.Single(v => v.VehicleId == "lead").Points;
        Assert.Equal([_now - 120, _now - 60, _now], points.Select(p => p.UnixTime));
        Assert.True(points[0].DistanceAlongM < points[1].DistanceAlongM && points[1].DistanceAlongM < points[2].DistanceAlongM);

        // The leader was where the follower is now 60 s ago; the trips are scheduled 3 min apart.
        var sample = await OnlyHeadwayAsync();
        Assert.Equal("lead", sample.LeaderVehicleId);
        Assert.InRange(sample.TimeHeadwaySec!.Value, 55, 75);
        Assert.InRange(sample.Ratio!.Value, 0.28, 0.45);
    }

    [Fact]
    public async Task TheNextTrip_StartsANewTrajectory()
    {
        // The leader ran the whole line as TWIN2 and is now on TWIN; the old pass must not be used.
        Report("lead", "TWIN2", 1200, 45.7605);
        Report("lead", "TWIN2", 1140, 45.7650);
        Report("lead", "TWIN2", 900, 45.7799);
        Report("lead", "TWIN", 121, 45.7605);   // unmatched: the matcher still searches near the old trip's end
        Report("lead", "TWIN", 120, 45.7605);
        Report("lead", "TWIN", 60, 45.7650);
        Report("lead", "TWIN", 0, 45.7700);
        Report("tail", "TWIN2", 0, 45.7650);
        await StoredAsync("tail");

        Assert.Equal([_now - 120, _now - 60, _now], (await StoredAsync("lead")).Trajectory.Select(s => s.UnixTime));
        Assert.InRange((await OnlyHeadwayAsync()).TimeHeadwaySec!.Value, 55, 75);
    }

    [Fact]
    public async Task ACorrectedTripMatch_KeepsTheTrajectory()
    {
        // Same pattern, still moving forward: the matcher changed its mind, the bus did not turn back.
        Report("bus", "TWIN2", 60, 45.7605);
        Report("bus", "TWIN2", 30, 45.7630);
        Report("bus", "TWIN", 0, 45.7650);

        var twin = await StoredAsync("bus");
        Assert.Equal("TWIN", twin.Match!.TripId);
        Assert.Equal([_now - 60, _now - 30, _now], twin.Trajectory.Select(s => s.UnixTime));
    }

    [Theory]
    [InlineData(double.NaN, 24.130)]
    [InlineData(45.765, double.PositiveInfinity)]
    public async Task ANonFinitePosition_IsIgnored_AndTheListStillWorks(double lat, double lon)
    {
        Report("broken", "TWIN", 0, lat, lon);
        Report("fine", "TWIN2", 0, 45.7650);
        await StoredAsync("fine");

        var vehicles = await _factory.CreateClient().GetFromJsonAsync<List<TwinVehicleDto>>("/api/twin/vehicles");
        Assert.Equal("fine", Assert.Single(vehicles!).VehicleId);
    }
}
