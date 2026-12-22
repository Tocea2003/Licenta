using Confluent.Kafka;
using Microsoft.Extensions.Options;
using Tursib.Contracts;
using TursibBackend.Services.Observability;
using TursibBackend.Services.Twin;

namespace TursibBackend.Services.Events;

/// <summary>
/// Reads validated positions from Kafka ("vehicle-positions") and fans them out
/// to the live state (SignalR, GTFS-RT) and the history queue.
/// Starts from the latest offset: the live view does not need old positions.
/// </summary>
public sealed class VehiclePositionConsumer : BackgroundService
{
    private readonly EventPipelineOptions options;
    private readonly LiveVehicleState state;
    private readonly HistorySampler sampler;
    private readonly HistoryQueue history;
    private readonly TwinQueue? twin;
    private readonly TursibMetrics metrics;
    private readonly ConsumerStatus status;
    private readonly ILogger<VehiclePositionConsumer> logger;

    // twin is null when the digital twin is switched off (Twin:Enabled=false); the default
    // parameter lets the DI container omit it then (it is not registered in that case).
    public VehiclePositionConsumer(
        IOptions<EventPipelineOptions> options,
        LiveVehicleState state,
        HistorySampler sampler,
        HistoryQueue history,
        TursibMetrics metrics,
        ConsumerStatus status,
        ILogger<VehiclePositionConsumer> logger,
        TwinQueue? twin = null)
    {
        this.options = options.Value;
        this.state = state;
        this.sampler = sampler;
        this.history = history;
        this.twin = twin;
        this.metrics = metrics;
        this.status = status;
        this.logger = logger;
    }

    // Consume() blocks, so run the loop on its own thread instead of the startup path
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Factory.StartNew(() => Run(stoppingToken), stoppingToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private void Run(CancellationToken stoppingToken)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = options.BootstrapServers,
            GroupId = options.GroupId,
            AutoOffsetReset = AutoOffsetReset.Latest,
            EnableAutoCommit = true,
            // Commit only what was actually processed
            EnableAutoOffsetStore = false,
            ClientId = "tursib-backend"
        };

        using var consumer = new ConsumerBuilder<string, byte[]>(config)
            .SetErrorHandler((_, e) => logger.LogWarning("Kafka: {Reason}", e.Reason))
            .SetPartitionsAssignedHandler((_, partitions) =>
            {
                status.AssignedPartitions = partitions.Count;
                logger.LogInformation("Kafka assigned {Count} partitions of {Topic}", partitions.Count, Topics.KafkaVehiclePositions);
            })
            // Also called when the group session times out, i.e. when the broker is gone
            .SetPartitionsRevokedHandler((_, _) => status.AssignedPartitions = 0)
            .Build();

        consumer.Subscribe(Topics.KafkaVehiclePositions);
        logger.LogInformation("Consuming {Topic} from {Servers}", Topics.KafkaVehiclePositions, options.BootstrapServers);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var result = consumer.Consume(stoppingToken);
                    if (result?.Message?.Value is { } value)
                        Handle(value);
                    if (result is not null)
                        consumer.StoreOffset(result);
                }
                catch (ConsumeException ex)
                {
                    logger.LogWarning("Kafka consume error: {Reason}", ex.Error.Reason);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
        finally
        {
            consumer.Close();
        }
    }

    /// <summary>Counts one Kafka message and fans it out, unless it is older than what the vehicle already reported.</summary>
    public void Handle(ReadOnlySpan<byte> value)
    {
        var position = ContractJson.TryDeserialize(value);
        if (position is null)
            return;

        metrics.PositionConsumed();
        if (!state.Upsert(position))
            return;

        twin?.TryEnqueue(position);
        if (sampler.ShouldRecord(position))
            history.TryEnqueue(position);
    }
}
