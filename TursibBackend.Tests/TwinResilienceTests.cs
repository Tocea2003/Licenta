using System.Collections.Concurrent;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tursib.Transit.Geometry;
using Tursib.Transit.Matching;
using TursibBackend.Data;
using TursibBackend.Hubs;
using TursibBackend.Models;
using TursibBackend.Services;
using TursibBackend.Services.Events;
using TursibBackend.Services.Twin;
using Xunit;
using ContractPosition = Tursib.Contracts.VehiclePosition;

namespace TursibBackend.Tests;

/// <summary>Back-pressure of the queue between the Kafka consumer and the twin (REQ-N-06).</summary>
public class TwinQueueResilienceTests
{
    private const int Capacity = 20_000;

    private static ContractPosition Numbered(int i) => new() { VehicleId = "v", RouteId = 1, Timestamp = i };

    [Fact]
    public async Task OverCapacity_DropsTheOldest_AndNeverBlocksOrRefusesTheProducer()
    {
        const int extra = 5_000;
        var queue = new TwinQueue();

        // Nobody reads: a blocking queue would hang here, a refusing one would return false.
        var accepted = await Task.Run(() => Enumerable.Range(0, Capacity + extra).Count(i => queue.TryEnqueue(Numbered(i))))
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(Capacity + extra, accepted);

        var kept = new List<long>();
        while (queue.Reader.TryRead(out var p)) kept.Add(p.Timestamp);

        // Exactly the newest 20 000, still in order.
        Assert.Equal(Enumerable.Range(extra, Capacity).Select(i => (long)i), kept);
    }

    [Fact]
    public void AfterAnOverflow_TheQueueKeepsWorking()
    {
        var queue = new TwinQueue();
        for (var i = 0; i <= Capacity; i++) queue.TryEnqueue(Numbered(i));
        while (queue.Reader.TryRead(out _)) { }

        Assert.True(queue.TryEnqueue(Numbered(-1)));
        Assert.True(queue.Reader.TryRead(out var next));
        Assert.Equal(-1, next.Timestamp);
        Assert.False(queue.Reader.TryRead(out _));
    }
}

/// <summary>A vehicle that goes silent and returns, with the same calls TwinService.PruneStale makes.</summary>
public class VehicleReturnTests
{
    private const int ServiceSec = 8 * 3600 + 120;

    [Fact]
    public void AVehicleThatDisappears_IsForgotten_AndIsMatchedAgainWhenItReturns()
    {
        var net = TwinTestHelper.WednesdayNetwork();
        var matcher = new TripMatcher(new MatcherOptions());
        var state = new NetworkState();
        state.SetNetwork(net);
        const long t0 = 1_800_000_000;

        void Report(VehicleObservation obs) =>
            state.Update(new VehicleTwin(TwinTestHelper.PositionFor(obs), matcher.Update(obs, net, ServiceSec), []));

        Report(TwinTestHelper.OnT0800("gone", t0));
        var staleAt = DateTimeOffset.FromUnixTimeSeconds(t0 + 121);
        foreach (var id in state.Prune(staleAt, TimeSpan.FromSeconds(120))) matcher.Forget(id);
        Assert.Empty(state.Snapshot());
        Assert.Empty(state.DrainChanged());          // no ghost is broadcast

        // Its trip is free again: another bus can infer it, without the "already owned" penalty.
        var substitute = matcher.Update(TwinTestHelper.OnT0800("substitute", t0 + 125) with { DeclaredTripId = null }, net, ServiceSec);
        Assert.Equal("T0800", substitute!.TripId);
        matcher.Forget("substitute");

        Report(TwinTestHelper.OnT0800("gone", t0 + 300));
        var back = Assert.Single(state.Snapshot());
        Assert.Equal("T0800", back.Match!.TripId);
        Assert.Equal(t0 + 300, back.UnixTime);
    }

    [Fact]
    public void LateAndRepeatedPositions_StopBeforeTheTwin()
    {
        // The guard is LiveVehicleState.Upsert, which VehiclePositionConsumer asks before enqueuing.
        var live = new LiveVehicleState();
        var queue = new TwinQueue();
        foreach (var ts in new long[] { 100, 104, 101, 104, 90, 105 })
        {
            var p = new ContractPosition { VehicleId = "a", RouteId = 1, Timestamp = ts };
            if (live.Upsert(p)) queue.TryEnqueue(p);
        }

        var seen = new List<long>();
        while (queue.Reader.TryRead(out var p)) seen.Add(p.Timestamp);
        Assert.Equal([100, 104, 104, 105], seen);    // an equal timestamp is accepted by design (QS-05)
    }
}

/// <summary>Twin loop with one-second ticks, captured warnings and a switch that makes episode writes fail.</summary>
public class ResilienceWebAppFactory : BunchingWebAppFactory
{
    public BunchingWriteFailure Database { get; } = new();
    public WarningLog Warnings { get; } = new();

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(services =>
        {
            services.ConfigureDbContext<ApplicationDbContext>(o => o.AddInterceptors(Database));
            services.AddSingleton<ILoggerProvider>(Warnings);
        });
    }

    /// <summary>Fails like a lost connection, but only for bunching episodes, so the network still loads.</summary>
    public sealed class BunchingWriteFailure : SaveChangesInterceptor
    {
        private int _failures;
        public volatile bool Down;
        public int Failures => Volatile.Read(ref _failures);

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Down && eventData.Context!.ChangeTracker.Entries<BunchingEvent>().Any())
            {
                Interlocked.Increment(ref _failures);
                throw new DbUpdateException("simulated: database unavailable");
            }
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    public sealed class WarningLog : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, string Message)> Entries { get; } = new();

        public int LoopFailures => Entries.Count(e => e.Category == typeof(TwinService).FullName);

        public ILogger CreateLogger(string categoryName) => new Sink(this, categoryName);

        public void Dispose() { }

        private sealed class Sink(WarningLog log, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel level) => level >= LogLevel.Warning;

            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format)
            {
                if (IsEnabled(level)) log.Entries.Enqueue((category, format(state, ex)));
            }
        }
    }
}

/// <summary>
/// Faults injected into the running twin loop. The twin is fed through <see cref="TwinQueue"/>, i.e.
/// behind the ingestion validator, so these cases are the second line of defence: whatever arrives,
/// the loop must survive and the next valid position must be processed. One host per test keeps the
/// injected faults apart.
/// </summary>
public class TwinLoopResilienceTests : IDisposable
{
    private readonly ResilienceWebAppFactory _factory = new();
    private readonly TwinQueue _queue;
    private readonly NetworkState _state;

    public TwinLoopResilienceTests()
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

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>A valid position on route 7, about halfway between stops P and Q.</summary>
    private static ContractPosition Valid(string id, long ts, double lat = 45.765) => new()
    {
        VehicleId = id, RouteId = 7, DirectionId = 0, TripId = "TWIN",
        Latitude = lat, Longitude = 24.130, Speed = 20, Heading = 0, Timestamp = ts
    };

    private VehicleTwin? Twin(string id) => _state.Snapshot().FirstOrDefault(t => t.VehicleId == id);

    private static async Task Until(Func<bool> condition, string what)
    {
        for (var i = 0; i < 300; i++)
        {
            if (condition()) return;
            await Task.Delay(50);
        }
        Assert.Fail($"Timed out waiting until {what}");
    }

    public static TheoryData<string, double, double, double, long?> BadPositions => new()
    {
        { "outside the city", 44.43, 26.10, 20, null },
        { "impossible coordinates", 1000, -2000, 20, null },
        { "absurd speed", 45.765, 24.130, 1e9, null },
        { "infinite speed", 45.765, 24.130, double.PositiveInfinity, null },
        { "not-a-number speed", 45.765, 24.130, double.NaN, null },
        { "not-a-number coordinates", double.NaN, double.NaN, 20, null },
        { "infinite coordinates", double.PositiveInfinity, 24.130, 20, null },
        { "timestamp beyond the calendar", 45.765, 24.130, 20, long.MaxValue },
        { "timestamp zero", 45.765, 24.130, 20, 0 },
    };

    [Fact]
    public async Task BadPositions_DoNotStopTheLoop_AndTheNextValidOneOfEachVehicleIsProcessed()
    {
        var now = Now;
        var cases = BadPositions.Select((row, i) => (Id: $"bad-{i}", Row: row)).ToList();
        foreach (var (id, row) in cases)
        {
            _queue.TryEnqueue(Valid(id, (long?)row[4] ?? now) with
            {
                Latitude = (double)row[1]!, Longitude = (double)row[2]!, Speed = (double)row[3]!
            });
            _queue.TryEnqueue(Valid(id, now + 1));
        }

        await Until(() => cases.All(c => Twin(c.Id) is { } t && t.UnixTime == now + 1), "every vehicle's valid position is stored");

        foreach (var (id, row) in cases)
        {
            var twin = Twin(id)!;
            Assert.True(twin.Match is { TripId: "TWIN" }, $"{row[0]}: the valid position is matched");
            Assert.InRange(twin.Match!.DistanceAlongM, 600, 740);    // 45.765 is ~667 m along S7
            Assert.All(twin.Trajectory, s => Assert.True(double.IsFinite(s.DistanceAlongM)));
        }
        // Only the timestamp no calendar can hold throws; the tick is logged, not fatal.
        Assert.Equal(1, _factory.Warnings.LoopFailures);
    }

    /// <summary>Bypasses LiveVehicleState on purpose: the twin itself must cope with a jumpy clock as well.</summary>
    private async Task<(VehicleTwin Twin, long Now)> FeedRepeatedAndBackwardTimestampsAsync()
    {
        var now = Now;
        long[] offsets = [-30, -30, -40, -20, -25, -10, -10];
        for (var i = 0; i < offsets.Length; i++)
            _queue.TryEnqueue(Valid("jumpy", now + offsets[i], 45.7650 + i * 0.0002));
        _queue.TryEnqueue(Valid("jumpy", now, 45.7670));
        await Until(() => Twin("jumpy")?.UnixTime == now, "the last position is stored");
        return (Twin("jumpy")!, now);
    }

    [Fact]
    public async Task RepeatedAndBackwardTimestamps_DoNotStopTheLoop_OrLoseTheTrip()
    {
        var (twin, _) = await FeedRepeatedAndBackwardTimestampsAsync();

        Assert.Equal("TWIN", twin.Match!.TripId);
        Assert.InRange(twin.Match.DistanceAlongM, 860, 920);         // 45.767 is ~890 m along S7
        Assert.Equal(0, _factory.Warnings.LoopFailures);
    }

    [Fact]
    public async Task TheTrajectory_HasOneSamplePerFiveSeconds_InTimeOrder()
    {
        var (twin, now) = await FeedRepeatedAndBackwardTimestampsAsync();

        Assert.Equal([now - 30, now - 20, now - 10, now], twin.Trajectory.Select(s => s.UnixTime));
    }

    [Fact]
    public async Task WithNoConnectedClient_PublishingIsANoOp()
    {
        var now = Now;
        _queue.TryEnqueue(Valid("alone", now));
        await Until(() => Twin("alone")?.UnixTime == now, "the first position is stored");
        _queue.TryEnqueue(Valid("alone", now + 1));
        await Until(() => Twin("alone")?.UnixTime == now + 1, "a later tick runs after the broadcast");

        Assert.Equal(0, _factory.Warnings.LoopFailures);
    }

    [Fact]
    public async Task WhenEpisodesCannotBeSaved_TheyAreStillPushed_AndTheLoopGoesOn()
    {
        _factory.Database.Down = true;
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, VehiclesHub.Path), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        var pushed = new TaskCompletionSource<BunchingMessageDto>();
        connection.On<BunchingMessageDto>(VehiclesHub.BunchingMessage, m => pushed.TrySetResult(m));
        await connection.StartAsync();
        await connection.InvokeAsync("WatchRoute", 7);

        // Two buses ~55 m apart open an episode after two evaluations.
        var now = Now;
        _queue.TryEnqueue(Valid("lead", now, 45.7655));
        _queue.TryEnqueue(Valid("tail", now, 45.7650) with { TripId = "TWIN2" });

        Assert.Equal("lead", (await pushed.Task.WaitAsync(TimeSpan.FromSeconds(15))).LeaderVehicleId);
        Assert.True(_factory.Database.Failures >= 1);

        _queue.TryEnqueue(Valid("later", now + 5));
        await Until(() => Twin("later") is not null, "positions are processed after the failed write");
        Assert.Equal(0, _factory.Warnings.LoopFailures);   // swallowed by the recorder, not by the loop

        using var scope = _factory.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().BunchingEvents.ToListAsync());
    }

    [Fact]
    public async Task ANonFinitePosition_DoesNotBreakTheVehicleListForEveryone()
    {
        var now = Now;
        _queue.TryEnqueue(Valid("nan", now) with { Latitude = double.NaN });
        _queue.TryEnqueue(Valid("fine", now));
        await Until(() => Twin("fine") is not null, "both positions are stored");

        var vehicles = await _factory.CreateClient().GetFromJsonAsync<List<TwinVehicleDto>>("/api/twin/vehicles");
        Assert.Contains(vehicles!, v => v.VehicleId == "fine");
    }

    [Fact]
    public async Task ABusThatStartsItsNextTrip_DoesNotReuseThePreviousTripsPassTimes()
    {
        // The leader ran TWIN2 end to end 20 min ago and is now on TWIN; the follower is 555 m behind.
        // The leader passed the follower's position 60 s ago on this trip, 1140 s ago on the previous one.
        var now = Now;
        _queue.TryEnqueue(Valid("lead", now - 1200, 45.7605) with { TripId = "TWIN2" });
        _queue.TryEnqueue(Valid("lead", now - 1140, 45.7650) with { TripId = "TWIN2" });
        _queue.TryEnqueue(Valid("lead", now - 900, 45.7799) with { TripId = "TWIN2" });
        _queue.TryEnqueue(Valid("lead", now - 120, 45.7605));
        _queue.TryEnqueue(Valid("lead", now - 60, 45.7650));
        _queue.TryEnqueue(Valid("lead", now, 45.7700));
        _queue.TryEnqueue(Valid("tail", now, 45.7650) with { TripId = "TWIN2" });
        await Until(() => Twin("tail") is not null, "both buses are stored");

        var headways = await _factory.CreateClient().GetFromJsonAsync<RouteHeadwaysDto>("/api/twin/routes/7/headways?directionId=0");
        var sample = Assert.Single(headways!.Samples);
        Assert.Equal("lead", sample.LeaderVehicleId);
        Assert.InRange(sample.TimeHeadwaySec!.Value, 50, 75);
    }
}
