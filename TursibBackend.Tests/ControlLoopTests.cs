using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;
using MQTTnet.Server;
using Tursib.Contracts;
using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Matching;
using Tursib.Transit.Simulation;
using TursibBackend.Data;
using TursibBackend.Hubs;
using TursibBackend.Services;
using TursibBackend.Services.Control;
using TursibBackend.Services.Observability;
using TursibBackend.Services.Twin;
using Xunit;
using ContractPosition = Tursib.Contracts.VehiclePosition;
using TwinSample = TursibBackend.Services.Twin.TrajectorySample;

namespace TursibBackend.Tests;

internal sealed class RecordingCommandPublisher : IHoldCommandPublisher
{
    public Channel<HoldCommand> Sent { get; } = Channel.CreateUnbounded<HoldCommand>();
    public bool Fail { get; set; }

    public Task PublishAsync(HoldCommand command, CancellationToken ct)
    {
        if (Fail) throw new InvalidOperationException("no broker");
        Sent.Writer.TryWrite(command);
        return Task.CompletedTask;
    }
}

internal static class ControlTestHelper
{
    public static ControlMqttGateway Gateway(ControlState state, TursibMetrics metrics, int port = 1) => new(
        Options.Create(new ControlOptions { Enabled = true, MqttPort = port }), state, metrics,
        NullLogger<ControlMqttGateway>.Instance);

    public static TursibMetrics Metrics() => new(
        new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>(),
        new NetworkState());

    public static void Acknowledge(ControlMqttGateway gateway, int routeId, string vehicleId, string commandId,
        string status = HoldCommandAck.Applied, string? reason = null) =>
        gateway.HandleAck(
            Topics.MqttCommandAck(routeId, vehicleId),
            ContractJson.Serialize(new HoldCommandAck
            {
                CommandId = commandId, VehicleId = vehicleId, Status = status, Reason = reason
            }),
            DateTimeOffset.UtcNow);
}

/// <summary>
/// The whole loop in process, without brokers: the simulation engine drives the buses, the matcher
/// and the coordinator watch them as the twin does, and the commands go back into the engine
/// through the executor, exactly as BusSimulator applies them.
/// </summary>
public class ClosedControlLoopTests
{
    private sealed class SilentHub : IHubContext<VehiclesHub>, IHubClients, IClientProxy
    {
        public List<HoldAdviceDto> Messages { get; } = [];

        public IHubClients Clients => this;
        public IGroupManager Groups => throw new NotSupportedException();

        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            if (method == VehiclesHub.ControlMessage) Messages.Add((HoldAdviceDto)args[0]!);
            return Task.CompletedTask;
        }

        public IClientProxy Group(string groupName) => this;
        public IClientProxy All => this;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => this;
        public IClientProxy Client(string connectionId) => this;
        IClientProxy IHubClients<IClientProxy>.Clients(IReadOnlyList<string> connectionIds) => this;
        IClientProxy IHubClients<IClientProxy>.Groups(IReadOnlyList<string> groupNames) => this;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => this;
        public IClientProxy User(string userId) => this;
        public IClientProxy Users(IReadOnlyList<string> userIds) => this;
    }

    [Fact]
    public async Task ADelayedBus_GetsItsFollowerHeld_AtControlStops_AndTheAdviceEndsApplied()
    {
        const int start = 7 * 3600;
        var net = SyntheticNetwork.Line(stops: 12, headwaySec: 300, firstStartSec: start, lastStartSec: start + 900, runSec: 70);
        var scenario = new SimulationScenario([SyntheticNetwork.RouteId], 0, start, start + 900,
            [new DelayInjection(SyntheticNetwork.TripIdAt(start + 300), 1, 200)]);
        var engine = new SimulationEngine(net, scenario, new SimulationOptions(Seed: 3));
        var executor = new HoldCommandExecutor(engine);
        var matcher = new TripMatcher(new MatcherOptions());

        var state = new ControlState();
        var metrics = ControlTestHelper.Metrics();
        var publisher = new RecordingCommandPublisher();
        var hub = new SilentHub();
        var coordinator = new ControlCoordinator(state, publisher, ServiceClock.Bucharest(), hub,
            Options.Create(new ControlOptions { Enabled = true }), Options.Create(new TwinOptions()), metrics,
            NullLogger<ControlCoordinator>.Instance);
        var gateway = ControlTestHelper.Gateway(state, metrics);

        var trajectories = new Dictionary<(string, string), List<TwinSample>>();
        var commands = new List<HoldCommand>();
        var epoch = 1_800_000_000L;

        for (var t = start; t < start + 2400; t += 2)
        {
            var unix = epoch + t;
            var outcomes = executor.Step(t - engine.NowSec, unix);
            foreach (var o in outcomes)
                ControlTestHelper.Acknowledge(gateway, 1, o.Request.VehicleId, o.Request.CommandId,
                    o.Applied ? HoldCommandAck.Applied : HoldCommandAck.Rejected, o.Reason);

            var twins = new List<VehicleTwin>();
            foreach (var v in engine.Vehicles)
            {
                var match = matcher.Update(new VehicleObservation(v.VehicleId, v.RouteId, v.DirectionId, v.TripId,
                    v.Position, v.HeadingDeg, v.SpeedMps * 3.6, unix), net, t);
                if (match is null) continue;
                if (!trajectories.TryGetValue((v.VehicleId, match.TripId), out var path))
                    trajectories[(v.VehicleId, match.TripId)] = path = [];
                path.Add(new TwinSample(unix, match.DistanceAlongM));
                twins.Add(new VehicleTwin(
                    new ContractPosition { VehicleId = v.VehicleId, RouteId = v.RouteId, Timestamp = unix },
                    match, path.ToArray()));
            }

            await coordinator.EvaluateAsync(net, twins, DateTimeOffset.FromUnixTimeSeconds(unix), CancellationToken.None);

            while (publisher.Sent.Reader.TryRead(out var c))
            {
                commands.Add(c);
                foreach (var o in executor.Accept(
                             new HoldRequest(c.CommandId, c.VehicleId, c.TripId, c.StopId, c.HoldSeconds, c.ExpiresAt), unix))
                    ControlTestHelper.Acknowledge(gateway, c.RouteId, o.Request.VehicleId, o.Request.CommandId,
                        o.Applied ? HoldCommandAck.Applied : HoldCommandAck.Rejected, o.Reason);
            }
        }

        var advice = state.List(null, 100);
        Assert.NotEmpty(commands);
        Assert.Equal(commands.Count, advice.Count);
        Assert.All(advice, a => Assert.Equal(AdviceState.Applied, a.State));

        // Each visit is advised once, only at control stops, and the engine held exactly that long.
        var controlStops = DefaultControlStopSelector.ControlIndexes(net.CanonicalPattern(1, 0)!);
        Assert.All(advice, a => Assert.Contains(a.Decision.StopIndex, controlStops));
        Assert.Equal(advice.Count, advice.Select(a => (a.Decision.TripId, a.Decision.StopId)).Distinct().Count());
        var holds = engine.RunToEnd(recordTrajectories: false).Holds;
        Assert.Equal(
            advice.Select(a => (a.Decision.TripId, a.Decision.StopId, (double)a.Decision.HoldSec)).Order(),
            holds.Select(h => (h.TripId, h.StopId, h.HoldSec)).Order());

        // The bus right behind the delayed one is the one held, and the console was told twice each.
        Assert.Contains(advice, a => a.Decision.TripId == SyntheticNetwork.TripIdAt(start + 600));
        Assert.Contains(hub.Messages, m => m.State == "sent");
        Assert.Contains(hub.Messages, m => m.State == "applied");
    }

    [Fact]
    public async Task ACommandThatCannotBeSent_IsExpired_NotLost()
    {
        var state = new ControlState();
        var coordinator = new ControlCoordinator(state, new RecordingCommandPublisher { Fail = true },
            ServiceClock.Bucharest(), new SilentHub(), Options.Create(new ControlOptions { Enabled = true }),
            Options.Create(new TwinOptions()), ControlTestHelper.Metrics(), NullLogger<ControlCoordinator>.Instance);
        var net = TwinTestHelper.WednesdayNetwork();

        state.Change(book => [book.Record(new HoldDecision("v", "T", 1, 0, 5, "S", 1, 30, 10, 60), "p", "x", 100, 60)]);
        await coordinator.EvaluateAsync(net, [], DateTimeOffset.FromUnixTimeSeconds(1000), CancellationToken.None);

        var advice = Assert.Single(state.List(null, 10));
        Assert.Equal((AdviceState.Expired, HoldAdviceBook.Timeout), (advice.State, advice.Reason));
    }
}

/// <summary>The backend's MQTT side against a real broker on the loopback interface (MQTTnet server).</summary>
public class ControlMqttGatewayTests
{
    internal static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public async Task PublishesTheCommandOnTheVehiclesTopic_AndRecordsItsAnswer()
    {
        var port = FreePort();
        var factory = new MqttFactory();
        using var broker = factory.CreateMqttServer(new MqttServerOptionsBuilder()
            .WithDefaultEndpoint()
            .WithDefaultEndpointBoundIPAddress(IPAddress.Loopback)
            .WithDefaultEndpointPort(port)
            .Build());
        await broker.StartAsync();

        var state = new ControlState();
        using var gateway = ControlTestHelper.Gateway(state, ControlTestHelper.Metrics(), port);
        await gateway.StartAsync(CancellationToken.None);

        using var vehicle = factory.CreateMqttClient();
        var received = new TaskCompletionSource<(string Topic, HoldCommand? Command)>();
        vehicle.ApplicationMessageReceivedAsync += e =>
        {
            received.TrySetResult((e.ApplicationMessage.Topic, ContractJson.TryDeserializeCommand(e.ApplicationMessage.PayloadSegment)));
            return Task.CompletedTask;
        };
        await vehicle.ConnectAsync(new MqttClientOptionsBuilder().WithTcpServer("127.0.0.1", port).Build());
        await vehicle.SubscribeAsync(Topics.MqttCommandFilter, MqttQualityOfServiceLevel.AtLeastOnce);

        state.Change(book => [book.Record(
            new HoldDecision("route_7_bus_1", "TWIN2", 7, 0, 701, "Q", 1, 45, 100, 180), "p", "cmd-1",
            DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 180)]);
        await gateway.PublishAsync(new HoldCommand
        {
            CommandId = "cmd-1", VehicleId = "route_7_bus_1", RouteId = 7, TripId = "TWIN2", StopId = 701, HoldSeconds = 45
        }, CancellationToken.None);

        var (topic, command) = await received.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal("tursib/vehicles/7/route_7_bus_1/command", topic);
        Assert.Equal(("cmd-1", 701, 45), (command!.CommandId, command.StopId, command.HoldSeconds));

        async Task Publish(string ackTopic, byte[] payload) => await vehicle.PublishAsync(new MqttApplicationMessageBuilder()
            .WithTopic(ackTopic).WithPayload(payload).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build());

        // Ignored: junk, and an answer published on another vehicle's topic.
        var ack = ContractJson.Serialize(new HoldCommandAck { CommandId = "cmd-1", VehicleId = "route_7_bus_1", Status = "applied" });
        await Publish(Topics.MqttCommandAck(7, "route_7_bus_1"), Encoding.UTF8.GetBytes("{not json"));
        await Publish(Topics.MqttCommandAck(7, "route_7_bus_0"), ack);
        Assert.Equal(AdviceState.Sent, Assert.Single(state.List(null, 10)).State);

        // The gateway subscribes in the background: repeat the answer until it is seen.
        for (var i = 0; i < 100 && state.List(null, 10)[0].State == AdviceState.Sent; i++)
        {
            await Publish(Topics.MqttCommandAck(7, "route_7_bus_1"), ack);
            await Task.Delay(100);
        }
        Assert.Equal(AdviceState.Applied, state.List(null, 10)[0].State);

        await gateway.StopAsync(CancellationToken.None);
        await broker.StopAsync();
    }
}

/// <summary>
/// Both ends over a real broker: the backend's gateway and the simulator's command listener with
/// its engine, so topics and payloads are checked against each other.
/// </summary>
public class ControlOverMqttTests
{
    [Fact]
    public async Task ACommandReachesTheSimulator_IsAppliedByTheEngine_AndAcknowledged()
    {
        var port = ControlMqttGatewayTests.FreePort();
        using var broker = new MqttFactory().CreateMqttServer(new MqttServerOptionsBuilder()
            .WithDefaultEndpoint()
            .WithDefaultEndpointBoundIPAddress(IPAddress.Loopback)
            .WithDefaultEndpointPort(port)
            .Build());
        await broker.StartAsync();

        var state = new ControlState();
        using var gateway = ControlTestHelper.Gateway(state, ControlTestHelper.Metrics(), port);
        await gateway.StartAsync(CancellationToken.None);
        await using var listener = await BusSimulator.CommandListener.ConnectAsync("127.0.0.1", port);

        var net = SyntheticNetwork.Line(firstStartSec: 600, lastStartSec: 600);
        var engine = new SimulationEngine(net,
            new SimulationScenario([SyntheticNetwork.RouteId], 0, 0, 3600, []), new SimulationOptions(Seed: 5));
        engine.Step(601 - engine.NowSec);
        var executor = new HoldCommandExecutor(engine);
        var vehicle = Assert.Single(engine.Vehicles);
        var stop = SyntheticNetwork.FirstStopId + 4;

        var unix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        state.Change(book => [book.Record(
            new HoldDecision(vehicle.VehicleId, vehicle.TripId, 1, 0, stop, "Stop 5", 4, 45, 100, 300),
            "p", "cmd-mqtt", unix, 180)]);
        var command = new HoldCommand
        {
            CommandId = "cmd-mqtt", VehicleId = vehicle.VehicleId, RouteId = 1, TripId = vehicle.TripId,
            StopId = stop, HoldSeconds = 45, IssuedAt = unix, ExpiresAt = unix + 180
        };

        // Both sides subscribe in the background and nothing is retained: resend until answered
        // (the simulator takes a redelivered command only once). One simulated second per pass.
        for (var i = 0; i < 200 && state.List(null, 1)[0].State == AdviceState.Sent; i++)
        {
            await gateway.PublishAsync(command, CancellationToken.None);
            await Task.Delay(50);
            await listener.PumpAsync(executor, [SyntheticNetwork.RouteId], 5, unix);
        }

        Assert.Equal(AdviceState.Applied, state.List(null, 1)[0].State);
        var hold = Assert.Single(engine.RunToEnd(recordTrajectories: false).Holds);
        Assert.Equal((vehicle.TripId, stop, 45d), (hold.TripId, hold.StopId, hold.HoldSec));

        await gateway.StopAsync(CancellationToken.None);
        await broker.StopAsync();
    }
}

/// <summary>Twin loop at 1 s with live control on; the broker side is replaced by a recorder.</summary>
public class ControlWebAppFactory : BunchingWebAppFactory
{
    internal RecordingCommandPublisher Publisher { get; } = new();

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Control:Enabled", "true");
        builder.UseSetting("Control:MqttPort", "1"); // nothing listens: the API must not care
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IHoldCommandPublisher>();
            services.AddSingleton<IHoldCommandPublisher>(Publisher);
        });
    }
}

public class ControlPipelineTests : IClassFixture<ControlWebAppFactory>
{
    private readonly ControlWebAppFactory _factory;

    public ControlPipelineTests(ControlWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TwinTestHelper.SeedAlwaysOn(db);
        BunchingTestHelper.SeedSecondTrip(db);
        factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();
    }

    [Fact]
    public async Task ACloseFollowerNearAControlStop_IsAdvised_AndTheConsoleSeesItApplied()
    {
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, VehiclesHub.Path), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        var messages = Channel.CreateUnbounded<HoldAdviceDto>();
        connection.On<HoldAdviceDto>(VehiclesHub.ControlMessage, m => messages.Writer.TryWrite(m));
        await connection.StartAsync();
        await connection.InvokeAsync("WatchRoute", 7);

        // Route 7: stops P 45.760, Q 45.770 (control stop), R 45.780. The leader passed the
        // follower's position about 70 s ago; the trips are scheduled 180 s apart.
        var queue = _factory.Services.GetRequiredService<TwinQueue>();
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        void Report(string id, string trip, int ago, double lat) => queue.TryEnqueue(new ContractPosition
        {
            VehicleId = id, RouteId = 7, DirectionId = 0, TripId = trip,
            Latitude = lat, Longitude = 24.130, Speed = 20, Heading = 0, Timestamp = now - ago
        });
        Report("route_7_bus_0", "TWIN", 100, 45.7660);
        Report("route_7_bus_0", "TWIN", 40, 45.7720);
        Report("route_7_bus_0", "TWIN", 0, 45.7760);
        Report("route_7_bus_1", "TWIN2", 0, 45.7690);

        var command = await _factory.Publisher.Sent.Reader.ReadAsync()
            .AsTask().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(("route_7_bus_1", 7, "TWIN2", 701), (command.VehicleId, command.RouteId, command.TripId, command.StopId));
        Assert.InRange(command.HoldSeconds, 60, 90);              // 0.8 · 180 − ~70
        Assert.Equal(180, command.ExpiresAt - command.IssuedAt);

        var sent = await messages.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal((command.CommandId, "sent", "Q"), (sent.Id, sent.State, sent.StopName));

        ControlTestHelper.Acknowledge(_factory.Services.GetRequiredService<ControlMqttGateway>(),
            7, command.VehicleId, command.CommandId);
        var applied = await messages.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal((command.CommandId, "applied"), (applied.Id, applied.State));

        var client = BunchingTestHelper.Client(_factory,
            await BunchingTestHelper.TokenAsync(_factory, "Admin", "control-admin"));
        var body = await client.GetFromJsonAsync<ControlStatusDto>("/api/control/advice?routeId=7");
        Assert.True(body!.Enabled);
        Assert.Equal("threshold(alpha=0.8,max=120s)", body.Policy);
        var row = Assert.Single(body.Advice);
        Assert.Equal(("applied", command.HoldSeconds, 180d), (row.State, row.HoldSec, row.ScheduledHeadwaySec));
        Assert.Empty((await client.GetFromJsonAsync<ControlStatusDto>("/api/control/advice?routeId=1"))!.Advice);

        var metrics = await _factory.CreateClient().GetStringAsync("/metrics");
        Assert.Equal(1, Metrics.Value(metrics, "tursib_control_commands_total{state=\"sent\"}"));
        Assert.Equal(1, Metrics.Value(metrics, "tursib_control_commands_total{state=\"applied\"}"));
        Assert.Equal(0, Metrics.Value(metrics, "tursib_control_commands_total{state=\"expired\"}"));
    }
}

public class ControlDisabledTests : IClassFixture<EventPipelineWebAppFactory>
{
    private readonly EventPipelineWebAppFactory _factory;

    public ControlDisabledTests(EventPipelineWebAppFactory factory) => _factory = factory;

    [Fact]
    public void ByDefault_NothingOfTheControlLoopRuns_EvenWithThePipelineOn()
    {
        Assert.Null(_factory.Services.GetService<ControlCoordinator>());
        Assert.Null(_factory.Services.GetService<ControlMqttGateway>());
        Assert.False(_factory.Services.GetRequiredService<ControlState>().Enabled);
    }

    [Fact]
    public async Task TheAdviceEndpoint_IsAdminOnly_AndSaysControlIsOff()
    {
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _factory.CreateClient().GetAsync("/api/control/advice")).StatusCode);
        var user = BunchingTestHelper.Client(_factory, await BunchingTestHelper.TokenAsync(_factory, "User", "control-user"));
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/control/advice")).StatusCode);

        var admin = BunchingTestHelper.Client(_factory, await BunchingTestHelper.TokenAsync(_factory, "Admin", "control-admin-off"));
        var body = await admin.GetFromJsonAsync<ControlStatusDto>("/api/control/advice");
        Assert.False(body!.Enabled);
        Assert.Null(body.Policy);
        Assert.Empty(body.Advice);
    }

    [Fact]
    public void AnUnknownPolicy_StopsTheStartUp()
    {
        using var factory = new EventPipelineWebAppFactory().WithWebHostBuilder(b =>
        {
            b.UseSetting("Control:Enabled", "true");
            b.UseSetting("Control:Policy", "magic");
        });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("Unknown holding policy", error.ToString());
    }
}
