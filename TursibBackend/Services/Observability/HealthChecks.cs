using Microsoft.Extensions.Diagnostics.HealthChecks;
using TursibBackend.Data;
using TursibBackend.Services.Availability;

namespace TursibBackend.Services.Observability;

/// <summary>Unhealthy (503) when the database cannot be reached or its migrations are not applied yet.</summary>
public sealed class DatabaseHealthCheck(ApplicationDbContext db, DatabaseState state) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        state.IsReady && await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy();
}

/// <summary>Partitions currently assigned to the Kafka consumer; written by the consumer, read by the health check.</summary>
public sealed class ConsumerStatus
{
    private volatile int _assignedPartitions;

    public int AssignedPartitions
    {
        get => _assignedPartitions;
        set => _assignedPartitions = value;
    }
}

/// <summary>
/// Degraded (still 200) while the consumer has no partitions: it is joining the group or the broker
/// is gone. Schedules and planning keep working and the map falls back to Firebase, so losing Kafka
/// must not take the whole API out of rotation. Registered only with the event pipeline.
/// </summary>
public sealed class ConsumerHealthCheck(ConsumerStatus status) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(status.AssignedPartitions > 0 ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded());
}
