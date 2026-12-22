using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace TursibIngestion.Tests;

/// <summary>The HTTP side of the service without the MQTT/Kafka worker.</summary>
public class IngestionWebAppFactory : WebApplicationFactory<IngestionStats>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureServices(services =>
            services.Remove(services.Single(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(IngestionWorker))));
}

public class IngestionMetricsTests
{
    [Fact]
    public async Task Metrics_StartAtZero_ThenFollowTheStats_WithRejectsByReason()
    {
        await using var factory = new IngestionWebAppFactory();
        var client = factory.CreateClient();
        var stats = factory.Services.GetRequiredService<IngestionStats>();

        var before = await client.GetStringAsync("/metrics");
        Assert.Contains("\ntursib_ingestion_received_total{} 0", before);
        foreach (var reason in PositionValidator.Reasons)
            Assert.Contains($"\ntursib_ingestion_rejected_total{{reason=\"{reason}\"}} 0", before);

        for (var i = 0; i < 3; i++) stats.OnReceived();
        stats.OnAccepted();
        stats.OnRejected("stale_timestamp");
        stats.OnRejected("stale_timestamp");
        stats.OnProduceError();

        // The exporter caches a response for 300 ms
        var after = before;
        for (var i = 0; i < 40 && !after.Contains("tursib_ingestion_received_total{} 3"); i++)
        {
            await Task.Delay(100);
            after = await client.GetStringAsync("/metrics");
        }
        Assert.Contains("\ntursib_ingestion_received_total{} 3", after);
        Assert.Contains("\ntursib_ingestion_accepted_total{} 1", after);
        Assert.Contains("\ntursib_ingestion_rejected_total{reason=\"stale_timestamp\"} 2", after);
        Assert.Contains("\ntursib_ingestion_rejected_total{reason=\"malformed_json\"} 0", after);
        Assert.Contains("\ntursib_ingestion_produce_errors_total{} 1", after);
    }

    [Fact]
    public async Task Health_StillReportsMqttState()
    {
        await using var factory = new IngestionWebAppFactory();
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health")).StatusCode);
        factory.Services.GetRequiredService<IngestionStats>().MqttConnected = true;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }
}
