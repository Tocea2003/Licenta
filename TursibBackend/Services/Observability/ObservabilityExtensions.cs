using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;

namespace TursibBackend.Services.Observability;

/// <summary>Metrics (Prometheus, <c>/metrics</c>) and health endpoints (<c>/health/*</c>), ADR-011.</summary>
public static class ObservabilityExtensions
{
    public const string MetricsPath = "/metrics";
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    private const string ReadyTag = "ready";

    public static IServiceCollection AddObservability(this IServiceCollection services)
    {
        services.AddSingleton<TursibMetrics>();
        services.AddOpenTelemetry().WithMetrics(metrics => metrics
            .AddMeter(TursibMetrics.MeterName)
            .AddAspNetCoreInstrumentation()
            .AddRuntimeInstrumentation()
            .AddPrometheusExporter(o =>
            {
                o.ScopeInfoEnabled = false;
                o.TargetInfoEnabled = false;
            }));
        services.ConfigureOpenTelemetryMeterProvider((provider, metrics) =>
        {
            // Create the instruments even when nothing else asks for them (pipeline off)
            provider.GetRequiredService<TursibMetrics>();
            var meters = provider.GetRequiredService<IMeterFactory>();
            metrics.AddView(instrument => SelectStream(instrument, meters));
        });

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag], timeout: TimeSpan.FromSeconds(5));
        return services;
    }

    /// <summary>Consumer state for the readiness endpoint; called by the event pipeline only.</summary>
    public static IServiceCollection AddConsumerHealth(this IServiceCollection services)
    {
        services.AddSingleton<ConsumerStatus>();
        services.AddHealthChecks().AddCheck<ConsumerHealthCheck>("consumer", tags: [ReadyTag]);
        return services;
    }

    public static void MapObservability(this IEndpointRouteBuilder app)
    {
        app.MapPrometheusScrapingEndpoint(MetricsPath)
            .AllowAnonymous().DisableRateLimiting().DisableHttpMetrics();

        // Liveness runs no check: a database outage must not make a supervisor restart the process
        app.MapHealthChecks(LivePath, new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteStatus })
            .AllowAnonymous().DisableRateLimiting().DisableHttpMetrics();

        // Readiness queries the database, so it keeps the normal per-IP limit
        app.MapHealthChecks(ReadyPath, new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag), ResponseWriter = WriteStatus })
            .AllowAnonymous().DisableHttpMetrics();
    }

    /// <summary>
    /// Allow-list of what /metrics exposes; null keeps the instrument as it is. The endpoint is
    /// public, so other built-in meters are dropped and HTTP requests keep only labels with a
    /// bounded set of values (the scheme, for one, can come from a client header).
    /// OpenTelemetry listens to the whole process by meter name; checking the scope keeps several
    /// hosts in one process (the tests) apart.
    /// </summary>
    private static MetricStreamConfiguration? SelectStream(Instrument instrument, IMeterFactory meters)
    {
        if (instrument.Meter.Name == "System.Runtime")
            return null;
        if (!ReferenceEquals(instrument.Meter.Scope, meters))
            return MetricStreamConfiguration.Drop;
        if (instrument.Meter.Name == TursibMetrics.MeterName)
            return null;
        return instrument.Name == "http.server.request.duration"
            ? new ExplicitBucketHistogramConfiguration
            {
                Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10],
                TagKeys = ["http.request.method", "http.route", "http.response.status_code"]
            }
            : MetricStreamConfiguration.Drop;
    }

    /// <summary>Statuses only: exception messages could reveal the database host.</summary>
    private static Task WriteStatus(HttpContext context, HealthReport report) =>
        context.Response.WriteAsJsonAsync(new
        {
            status = Name(report.Status),
            checks = report.Entries.ToDictionary(e => e.Key, e => Name(e.Value.Status))
        });

    private static string Name(HealthStatus status) => status.ToString().ToLowerInvariant();
}
