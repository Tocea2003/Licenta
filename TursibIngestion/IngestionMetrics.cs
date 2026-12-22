using System.Diagnostics.Metrics;
using OpenTelemetry.Metrics;

namespace TursibIngestion;

/// <summary>
/// Exposes <see cref="IngestionStats"/> as Prometheus metrics on /metrics (ADR-011). The counters
/// stay in IngestionStats, which /health also reads; the instruments only observe them.
/// </summary>
public sealed class IngestionMetrics
{
    public const string MeterName = "Tursib";

    public IngestionMetrics(IMeterFactory meters, IngestionStats stats)
    {
        var meter = meters.Create(MeterName);
        meter.CreateObservableCounter("tursib.ingestion.received", () => stats.Received,
            "{message}", "MQTT messages received.");
        meter.CreateObservableCounter("tursib.ingestion.accepted", () => stats.Accepted,
            "{message}", "Messages that passed validation.");
        meter.CreateObservableCounter("tursib.ingestion.rejected", () => Rejected(stats),
            "{message}", "Messages sent to the dead-letter topic, by reason.");
        meter.CreateObservableCounter("tursib.ingestion.produce.errors", () => stats.ProduceErrors,
            "{error}", "Failed Kafka deliveries.");
    }

    // Every known reason is reported from the start, so the first reject shows up in rate()
    private static IEnumerable<Measurement<long>> Rejected(IngestionStats stats) =>
        PositionValidator.Reasons.Union(stats.RejectReasons.Keys).Select(reason =>
            new Measurement<long>(stats.RejectReasons.GetValueOrDefault(reason), new KeyValuePair<string, object?>("reason", reason)));
}

public static class IngestionMetricsExtensions
{
    public static IServiceCollection AddIngestionMetrics(this IServiceCollection services)
    {
        services.AddSingleton<IngestionMetrics>();
        services.AddOpenTelemetry().WithMetrics(metrics => metrics
            .AddMeter(IngestionMetrics.MeterName)
            .AddRuntimeInstrumentation()
            .AddPrometheusExporter(o =>
            {
                o.ScopeInfoEnabled = false;
                o.TargetInfoEnabled = false;
            }));
        // The instruments exist only once this object does, and nothing else asks for it
        services.ConfigureOpenTelemetryMeterProvider((provider, _) => provider.GetRequiredService<IngestionMetrics>());
        return services;
    }
}
