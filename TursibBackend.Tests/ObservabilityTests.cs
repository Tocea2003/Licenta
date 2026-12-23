using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tursib.Contracts;
using TursibBackend.Data;
using TursibBackend.Services;
using TursibBackend.Services.Events;
using TursibBackend.Services.Observability;
using TursibBackend.Services.Twin;
using Xunit;

namespace TursibBackend.Tests;

/// <summary>
/// Reads /metrics. The Tursib and HTTP series belong to one host (ObservabilityExtensions filters by
/// meter scope), so classes running in parallel do not disturb each other's values.
/// </summary>
internal static class Metrics
{
    /// <summary>Value of <paramref name="series"/> (name plus labels, if any), or null when it is absent.</summary>
    public static double? Value(string body, string series)
    {
        if (!series.EndsWith('}')) series += "{}";   // how the exporter writes a series without labels
        var line = body.Split('\n').FirstOrDefault(l => l.StartsWith(series + " ", StringComparison.Ordinal));
        return line is null ? null : double.Parse(line[(series.Length + 1)..].Split(' ')[0], CultureInfo.InvariantCulture);
    }

    /// <summary>Scrapes until every series reaches its minimum; the exporter caches a response for 300 ms.</summary>
    public static async Task<string> WaitForAsync(HttpClient client, params (string Series, double AtLeast)[] expected)
    {
        var body = "";
        for (var i = 0; i < 80; i++)
        {
            body = await client.GetStringAsync(ObservabilityExtensions.MetricsPath);
            if (expected.All(e => Value(body, e.Series) >= e.AtLeast))
                return body;
            await Task.Delay(250);
        }
        Assert.Fail($"Not reached: {string.Join(", ", expected)} in\n{body}");
        return body;
    }

    public static VehiclePosition Position(string vehicleId, string? tripId = null, double latitude = 45.765, long ageSec = 0) => new()
    {
        VehicleId = vehicleId, RouteId = 7, DirectionId = 0, TripId = tripId,
        Latitude = latitude, Longitude = 24.130, Speed = 20, Heading = 0,
        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ageSec
    };
}

/// <summary>Fast evaluation, and vehicles leave the headway pairing soon, so an episode also closes within the test.</summary>
public class MetricsWebAppFactory : TwinWebAppFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Twin:EvaluateEverySec", "1");
        builder.UseSetting("Twin:BunchingEvaluateEverySec", "1");
        builder.UseSetting("Twin:HeadwayMaxAgeSec", "6");
    }
}

public class PipelineMetricsTests : IClassFixture<MetricsWebAppFactory>
{
    private readonly MetricsWebAppFactory _factory;

    public PipelineMetricsTests(MetricsWebAppFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TwinTestHelper.SeedAlwaysOn(db);
        BunchingTestHelper.SeedSecondTrip(db);
        factory.Services.GetRequiredService<ReferenceDataCache>().Invalidate();
    }

    [Fact]
    public async Task PositionsAreCounted_FromTheConsumerToTheBunchingEpisode()
    {
        var consumer = ActivatorUtilities.CreateInstance<VehiclePositionConsumer>(_factory.Services);
        var client = _factory.CreateClient();

        // Two buses ~55 m apart (they bunch), each 2 s old when consumed
        consumer.Handle(ContractJson.Serialize(Metrics.Position("route_7_bus_0", "TWIN", 45.7655, ageSec: 2)));
        consumer.Handle(ContractJson.Serialize(Metrics.Position("route_7_bus_1", "TWIN2", 45.7650, ageSec: 2)));
        consumer.Handle("{not json"u8);

        var body = await Metrics.WaitForAsync(client,
            ("tursib_positions_consumed_total", 2),
            ("tursib_twin_vehicles{state=\"matched\"}", 2),
            ("tursib_twin_position_age_seconds_count", 2),
            ("tursib_twin_evaluation_duration_seconds_count", 1),
            ("tursib_signalr_messages_total{type=\"positions\"}", 1),
            ("tursib_signalr_messages_total{type=\"twin\"}", 1),
            ("tursib_signalr_messages_total{type=\"bunching\"}", 1),
            ("tursib_bunching_episodes_opened_total", 1),
            ("tursib_bunching_episodes_open", 1));

        Assert.Equal(2, Metrics.Value(body, "tursib_positions_consumed_total"));   // the malformed one is not a position
        Assert.Equal(0, Metrics.Value(body, "tursib_twin_position_age_seconds_bucket{le=\"1\"}"));   // both were at least 2 s old
        Assert.Contains("# TYPE tursib_twin_evaluation_duration_seconds histogram", body);
        Assert.Contains("# TYPE tursib_twin_vehicles gauge", body);
        // /metrics is public
        Assert.DoesNotContain("route_7_bus", body);
        Assert.DoesNotContain("TWIN", body);

        // Both vehicles go silent: the pair disappears and the episode closes
        body = await Metrics.WaitForAsync(client, ("tursib_bunching_episodes_closed_total", 1));
        Assert.Equal(0, Metrics.Value(body, "tursib_bunching_episodes_open"));
    }

    [Fact]
    public async Task HistoryRows_AreCountedOnceSaved()
    {
        using var writer = ActivatorUtilities.CreateInstance<HistoryWriter>(_factory.Services);
        var queue = _factory.Services.GetRequiredService<HistoryQueue>();
        queue.TryEnqueue(Metrics.Position("history_0"));
        queue.TryEnqueue(Metrics.Position("history_1"));

        await writer.StartAsync(CancellationToken.None);
        await Metrics.WaitForAsync(_factory.CreateClient(), ("tursib_history_rows_written_total", 2));
        await writer.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Readiness_IsDegradedButOk_UntilTheConsumerHasPartitions()
    {
        var client = _factory.CreateClient();
        var status = _factory.Services.GetRequiredService<ConsumerStatus>();

        var waiting = await client.GetAsync(ObservabilityExtensions.ReadyPath);
        Assert.Equal(HttpStatusCode.OK, waiting.StatusCode);
        Assert.Equal("""{"status":"degraded","checks":{"consumer":"degraded","database":"healthy"}}""", await waiting.Content.ReadAsStringAsync());

        status.AssignedPartitions = 6;
        Assert.Equal("""{"status":"healthy","checks":{"consumer":"healthy","database":"healthy"}}""",
            await client.GetStringAsync(ObservabilityExtensions.ReadyPath));
    }
}

public class TwinQueueMetricsTests : IClassFixture<AuthWebAppFactory>
{
    private readonly AuthWebAppFactory _factory;

    public TwinQueueMetricsTests(AuthWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task PositionsDroppedByAFullQueue_AreCounted()
    {
        // No reader on this queue, so everything over its capacity pushes out an old position
        var queue = new TwinQueue(_factory.Services.GetRequiredService<TursibMetrics>());
        for (var i = 0; i < TwinQueue.Capacity + 5; i++)
            Assert.True(queue.TryEnqueue(Metrics.Position("bus")));

        var body = await Metrics.WaitForAsync(_factory.CreateClient(), ("tursib_twin_queue_dropped_total", 5));
        Assert.Equal(5, Metrics.Value(body, "tursib_twin_queue_dropped_total"));
    }
}

/// <summary>Two requests per minute for the rate-limited part of the API; the pipeline is off.</summary>
public class StrictGeneralLimitFactory : AuthWebAppFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:GeneralPermitLimit", "2");
    }
}

public class PublicObservabilityEndpointTests : IClassFixture<StrictGeneralLimitFactory>
{
    private readonly StrictGeneralLimitFactory _factory;

    public PublicObservabilityEndpointTests(StrictGeneralLimitFactory factory) => _factory = factory;

    private static async Task<HttpStatusCode> GetAsync(HttpClient client, string path, string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Forwarded-For", clientIp);
        return (await client.SendAsync(request)).StatusCode;
    }

    [Theory]
    [InlineData("/metrics", "203.0.113.20")]
    [InlineData("/health/live", "203.0.113.21")]
    public async Task IsAnonymous_AndNotRateLimited(string path, string clientIp)
    {
        var client = _factory.CreateClient();
        for (var i = 0; i < 6; i++)
            Assert.Equal(HttpStatusCode.OK, await GetAsync(client, path, clientIp));

        // Those requests used none of the client's allowance, and the limiter itself is on
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/api/routes", clientIp));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, "/api/routes", clientIp));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync(client, "/api/routes", clientIp));
    }

    [Fact]
    public async Task PipelineOff_ReportsZeros_AndReadinessHasOnlyTheDatabase()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/metrics");
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();

        foreach (var series in new[]
                 {
                     "tursib_positions_consumed_total", "tursib_twin_queue_dropped_total", "tursib_history_rows_written_total",
                     "tursib_twin_vehicles{state=\"matched\"}", "tursib_twin_vehicles{state=\"unmatched\"}",
                     "tursib_signalr_messages_total{type=\"positions\"}", "tursib_signalr_messages_total{type=\"twin\"}",
                     "tursib_signalr_messages_total{type=\"bunching\"}", "tursib_bunching_episodes_opened_total",
                     "tursib_bunching_episodes_closed_total", "tursib_bunching_episodes_open",
                     "tursib_signalr_messages_total{type=\"control\"}", "tursib_control_commands_total{state=\"sent\"}",
                     "tursib_control_commands_total{state=\"applied\"}", "tursib_control_commands_total{state=\"expired\"}"
                 })
            Assert.True(Metrics.Value(body, series) == 0, $"{series} in\n{body}");
        Assert.Contains("dotnet_", body);

        Assert.Equal("""{"status":"healthy","checks":{"database":"healthy"}}""", await client.GetStringAsync("/health/ready"));
    }

    [Fact]
    public async Task AnswersAPrometheusServer_CompressedAndInItsPreferredFormat()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/metrics");
        request.Headers.Add("Accept", "application/openmetrics-text;version=1.0.0;q=0.5,text/plain;version=0.0.4;q=0.2,*/*;q=0.1");
        request.Headers.Add("Accept-Encoding", "gzip");

        var response = await _factory.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var stream = response.Content.Headers.ContentEncoding.Contains("gzip")
            ? new GZipStream(await response.Content.ReadAsStreamAsync(), CompressionMode.Decompress)
            : await response.Content.ReadAsStreamAsync();
        var body = await new StreamReader(stream).ReadToEndAsync();
        Assert.Contains("tursib_positions_consumed_total", body);
        Assert.EndsWith("# EOF\n", body);   // OpenMetrics
    }

    [Fact]
    public async Task HttpMetrics_UseRouteTemplates_NeverRawPaths()
    {
        var client = _factory.CreateClient();
        await GetAsync(client, "/api/routes/987654", "203.0.113.22");
        await GetAsync(client, "/no-such-page-987654", "203.0.113.22");

        var body = "";
        for (var i = 0; i < 40 && !body.Contains("api/Routes/{id}", StringComparison.OrdinalIgnoreCase); i++)
        {
            await Task.Delay(100);
            body = await client.GetStringAsync("/metrics");
        }

        Assert.Contains("api/Routes/{id}", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("987654", body);
        Assert.DoesNotContain("203.0.113", body);
        Assert.DoesNotContain("scheme", body);
    }
}

/// <summary>Starts on the in-memory database, then every new DbContext points at a closed port.</summary>
public class FailingDatabaseFactory : AuthWebAppFactory
{
    public volatile bool DatabaseDown;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(services => services.AddScoped(provider => new ApplicationDbContext(DatabaseDown
            ? new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql("Host=127.0.0.1;Port=1;Database=secret_db;Username=secret_user;Password=x;Timeout=2", o => o.EnableRetryOnFailure()).Options
            : provider.GetRequiredService<DbContextOptions<ApplicationDbContext>>())));
    }
}

public class ReadinessTests : IClassFixture<FailingDatabaseFactory>
{
    private readonly FailingDatabaseFactory _factory;

    public ReadinessTests(FailingDatabaseFactory factory) => _factory = factory;

    [Fact]
    public async Task DatabaseDown_FailsReadiness_ButNotLiveness()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

        _factory.DatabaseDown = true;

        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        // Statuses only, nothing about the connection
        Assert.Equal("""{"status":"unhealthy","checks":{"database":"unhealthy"}}""", await ready.Content.ReadAsStringAsync());

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("healthy", JsonDocument.Parse(await live.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/metrics")).StatusCode);
    }
}
