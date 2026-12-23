using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Extensions.ManagedClient;
using MQTTnet.Protocol;
using Tursib.Contracts;
using TursibBackend.Services.Observability;

namespace TursibBackend.Services.Control;

/// <summary>
/// The backend's MQTT connection of the control loop: publishes holding commands (QoS 1, not
/// retained) and records the vehicles' answers. Reconnects on its own; commands queued while the
/// broker is away carry an expiry, so late delivery does no harm.
/// </summary>
public sealed class ControlMqttGateway : BackgroundService, IHoldCommandPublisher
{
    /// <summary>An answer is a few hundred bytes; anything much larger is not one.</summary>
    private const int MaxAckBytes = 4 * 1024;

    private readonly IManagedMqttClient _client = new MqttFactory().CreateManagedMqttClient();
    private readonly ControlOptions _options;
    private readonly ControlState _state;
    private readonly TursibMetrics _metrics;
    private readonly ILogger<ControlMqttGateway> _logger;

    public ControlMqttGateway(IOptions<ControlOptions> options, ControlState state, TursibMetrics metrics,
        ILogger<ControlMqttGateway> logger)
    {
        _options = options.Value;
        _state = state;
        _metrics = metrics;
        _logger = logger;
    }

    public Task PublishAsync(HoldCommand command, CancellationToken ct) =>
        _client.EnqueueAsync(new MqttApplicationMessageBuilder()
            .WithTopic(Topics.MqttCommand(command.RouteId, command.VehicleId))
            .WithPayload(ContractJson.Serialize(command))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build());

    /// <summary>Records one answer; malformed, unknown or mismatched ones are ignored.</summary>
    public void HandleAck(string topic, ReadOnlySpan<byte> payload, DateTimeOffset now)
    {
        if (payload.Length > MaxAckBytes) return;
        if (Topics.FromMqttCommandAckTopic(topic) is not { } from) return;
        if (ContractJson.TryDeserializeAck(payload) is not { } ack || ack.VehicleId != from.VehicleId) return;
        if (ack.Status is not (HoldCommandAck.Applied or HoldCommandAck.Rejected)) return;

        var changed = _state.Change(book => [book.Acknowledge(
            ack.CommandId, ack.VehicleId, ack.Status == HoldCommandAck.Applied, ack.Reason, now.ToUnixTimeSeconds())]);
        foreach (var advice in changed)
            _metrics.ControlCommand(advice.State);
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        _client.ConnectedAsync += _ =>
        {
            _logger.LogInformation("Control: MQTT connected to {Host}:{Port}", _options.MqttHost, _options.MqttPort);
            return Task.CompletedTask;
        };
        _client.DisconnectedAsync += e =>
        {
            if (e.ClientWasConnected)
                _logger.LogWarning("Control: MQTT disconnected: {Reason}", e.Reason);
            return Task.CompletedTask;
        };
        _client.ApplicationMessageReceivedAsync += e =>
        {
            HandleAck(e.ApplicationMessage.Topic, e.ApplicationMessage.PayloadSegment, DateTimeOffset.UtcNow);
            return Task.CompletedTask;
        };

        await _client.SubscribeAsync(Topics.MqttCommandAckFilter, MqttQualityOfServiceLevel.AtLeastOnce);
        // Connects in the background, so an unreachable broker does not delay the API.
        await _client.StartAsync(new ManagedMqttClientOptionsBuilder()
            .WithAutoReconnectDelay(TimeSpan.FromSeconds(5))
            .WithMaxPendingMessages(500)
            .WithPendingMessagesOverflowStrategy(MQTTnet.Server.MqttPendingMessagesOverflowStrategy.DropOldestQueuedMessage)
            .WithClientOptions(new MqttClientOptionsBuilder()
                .WithTcpServer(_options.MqttHost, _options.MqttPort)
                .WithClientId($"tursib-control-{Guid.NewGuid():N}")
                .WithCleanSession()
                .Build())
            .Build());
        await base.StartAsync(cancellationToken);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.CompletedTask;

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            await _client.StopAsync();
        }
        catch (ObjectDisposedException)
        {
            // The host can be stopped again after its services were disposed (tests do).
        }
    }

    public override void Dispose()
    {
        _client.Dispose();
        base.Dispose();
    }
}
