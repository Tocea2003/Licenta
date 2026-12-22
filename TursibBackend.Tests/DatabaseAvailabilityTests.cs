using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using TursibBackend.Data;
using TursibBackend.Services.Availability;
using Xunit;

namespace TursibBackend.Tests;

internal static class Unreachable
{
    /// <summary>Nothing listens on port 1, so every connection is refused at once.</summary>
    public const string Connection = "Host=127.0.0.1;Port=1;Database=secret_db;Username=secret_user;Password=x;Timeout=2";

    public static async Task AssertDatabaseUnavailableAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
        var body = await response.Content.ReadAsStringAsync();
        var json = JsonDocument.Parse(body).RootElement;
        Assert.Equal(DatabaseUnavailableMiddleware.ErrorCode, json.GetProperty("error").GetString());
        Assert.Equal(DatabaseUnavailableMiddleware.Message, json.GetProperty("message").GetString());
        Assert.DoesNotContain("secret", body);
    }
}

/// <summary>The real Npgsql setup of Program.cs, against a database that is not there from the start.</summary>
public class NoDatabaseFactory : AuthWebAppFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Database:StartupWaitSeconds", "1");
        builder.ConfigureServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>)
                         || d.ServiceType.FullName?.Contains("EntityFrameworkCore") == true).ToList())
                services.Remove(d);
            services.AddDbContext<ApplicationDbContext>(o =>
                o.UseNpgsql(Unreachable.Connection, npgsql => npgsql.EnableRetryOnFailure()));
        });
    }
}

public class StartWithoutDatabaseTests : IClassFixture<NoDatabaseFactory>
{
    private readonly HttpClient _client;

    public StartWithoutDatabaseTests(NoDatabaseFactory factory) => _client = factory.CreateClient();

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/metrics")]
    [InlineData("/gtfs-rt/vehicle-positions")]
    public async Task EndpointsThatNeedNoDatabase_Answer(string path)
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Readiness_IsNotReady()
    {
        var ready = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("""{"status":"unhealthy","checks":{"database":"unhealthy"}}""", await ready.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api/routes")]
    [InlineData("/api/stations")]
    [InlineData("/api/twin/network")]
    public async Task DatabaseEndpoints_Answer503(string path)
    {
        await Unreachable.AssertDatabaseUnavailableAsync(await _client.GetAsync(path));
    }

    [Fact]
    public async Task The503_CarriesCorsHeaders_SoTheBrowserCanReadIt()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/routes");
        request.Headers.Add("Origin", "https://licenta-six-sand.vercel.app");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("https://licenta-six-sand.vercel.app",
            Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }
}

/// <summary>Fails like an unreachable database until <see cref="Allow"/> is set.</summary>
public sealed class FlakyInitializer(IServiceScopeFactory scopes, DatabaseState state,
    IOptions<DatabaseStartupOptions> options, ILogger<DatabaseInitializer> logger)
    : DatabaseInitializer(scopes, state, options, logger)
{
    private int _attempts;

    public volatile bool Allow;
    public int Attempts => Volatile.Read(ref _attempts);

    protected override Task InitializeAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _attempts);
        return Allow ? base.InitializeAsync(ct) : throw new NpgsqlException("unreachable");
    }
}

public class FlakyDatabaseFactory : AuthWebAppFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Database:RetryInitialDelaySeconds", "0.05");
        builder.UseSetting("Database:RetryMaxDelaySeconds", "0.2");
        builder.ConfigureServices(services => services.AddSingleton<DatabaseInitializer, FlakyInitializer>());
    }
}

public class DatabaseRetryTests : IClassFixture<FlakyDatabaseFactory>
{
    private readonly FlakyDatabaseFactory _factory;

    public DatabaseRetryTests(FlakyDatabaseFactory factory) => _factory = factory;

    [Fact]
    public async Task Initialization_IsRetried_UntilItSucceeds()
    {
        var client = _factory.CreateClient();
        var initializer = (FlakyInitializer)_factory.Services.GetRequiredService<DatabaseInitializer>();
        await Unreachable.AssertDatabaseUnavailableAsync(await client.GetAsync("/api/routes"));
        await WaitUntilAsync(() => initializer.Attempts >= 3);

        initializer.Allow = true;
        await WaitUntilAsync(() => _factory.Services.GetRequiredService<DatabaseState>().IsReady);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/routes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(50);
        Assert.True(condition());
    }
}

/// <summary>Starts on the in-memory database, then every new DbContext points at a closed port.</summary>
public class LostDatabaseFactory : AuthWebAppFactory
{
    public volatile bool DatabaseDown;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        // No retry strategy, so the failing requests of this test do not back off for a minute
        builder.ConfigureServices(services => services.AddScoped(provider => new ApplicationDbContext(DatabaseDown
            ? new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(Unreachable.Connection).Options
            : provider.GetRequiredService<DbContextOptions<ApplicationDbContext>>())));
    }
}

public class DatabaseLostAfterStartupTests : IClassFixture<LostDatabaseFactory>
{
    private readonly LostDatabaseFactory _factory;

    public DatabaseLostAfterStartupTests(LostDatabaseFactory factory) => _factory = factory;

    [Fact]
    public async Task DatabaseEndpoints_Answer503_AlsoWhereTheControllerCatchesErrors()
    {
        var client = _factory.CreateClient();
        // Empty database, but it answers
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/routes/12345")).StatusCode);

        _factory.DatabaseDown = true;

        await Unreachable.AssertDatabaseUnavailableAsync(await client.GetAsync("/api/routes/12345"));
        await Unreachable.AssertDatabaseUnavailableAsync(await client.PostAsJsonAsync("/api/routing/calculate",
            new { startStationId = 1, endStationId = 2 }));
        await Unreachable.AssertDatabaseUnavailableAsync(await client.PostAsJsonAsync("/api/auth/login",
            new { username = "someone", password = "whatever-1" }));
    }
}

public class DatabaseErrorsTests
{
    private static PostgresException Postgres(string sqlState) => new("message", "FATAL", "FATAL", sqlState);

    [Theory]
    [InlineData("Host=127.0.0.1;Port=1;Timeout=2;Username=u;Password=p")]
    [InlineData("Host=no-such-host.invalid;Timeout=2;Username=u;Password=p")]
    public async Task ConnectionFailures_AreUnavailability(string connection)
    {
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options);

        var error = await Assert.ThrowsAnyAsync<Exception>(() => db.Routes.ToListAsync());

        Assert.True(DatabaseErrors.IsUnavailable(error), error.ToString());
        Assert.True(DatabaseErrors.IsUnavailable(new RetryLimitExceededException("retries used up", error)));
    }

    [Theory]
    [InlineData("08006")]
    [InlineData("28P01")]
    [InlineData("57P03")]
    [InlineData("53300")]
    [InlineData("XX000")]   // Supabase pooler for a paused project
    public void ServerRefusals_AreUnavailability(string sqlState) =>
        Assert.True(DatabaseErrors.IsUnavailable(new InvalidOperationException("wrapped", Postgres(sqlState))));

    [Fact]
    public void OtherErrors_AreNot()
    {
        Assert.False(DatabaseErrors.IsUnavailable(new DbUpdateException("duplicate", Postgres("23505"))));
        Assert.False(DatabaseErrors.IsUnavailable(Postgres("42P01")));
        Assert.False(DatabaseErrors.IsUnavailable(new HttpRequestException("Google is down", new System.Net.Sockets.SocketException())));
    }
}
