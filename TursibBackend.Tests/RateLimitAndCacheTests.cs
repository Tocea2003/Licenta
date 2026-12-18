using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TursibBackend.Data;
using TursibBackend.Models;
using TursibBackend.Services;
using Xunit;

namespace TursibBackend.Tests;

/// <summary>Auth limit lowered to 2/min so the limiter can be hit quickly.</summary>
public class StrictAuthLimitFactory : AuthWebAppFactory
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:AuthPermitLimit", "2");
    }
}

public class RateLimitTests : IClassFixture<StrictAuthLimitFactory>
{
    private readonly StrictAuthLimitFactory _factory;

    public RateLimitTests(StrictAuthLimitFactory factory) => _factory = factory;

    private static HttpRequestMessage Login(string clientIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { username = "nobody", password = "wrong-password" })
        };
        request.Headers.Add("X-Forwarded-For", clientIp);
        return request;
    }

    [Fact]
    public async Task Login_Returns429_AfterAuthLimit_PerClientIp()
    {
        var client = _factory.CreateClient();

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.SendAsync(Login("203.0.113.1"))).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.SendAsync(Login("203.0.113.1"))).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(Login("203.0.113.1"))).StatusCode);

        // Another client (as reported by the proxy) has its own window
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.SendAsync(Login("203.0.113.2"))).StatusCode);
    }

    [Fact]
    public async Task PublicEndpoints_AreNotLimitedByTheAuthPolicy()
    {
        var client = _factory.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/routes");
            request.Headers.Add("X-Forwarded-For", "203.0.113.9");
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
        }
    }
}

public class ReferenceDataCacheTests
{
    [Fact]
    public void Invalidate_EvictsEntriesCreatedBefore_ButNotAfter()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var reference = new ReferenceDataCache();

        cache.Set("before", 1, reference.EntryOptions(TimeSpan.FromMinutes(30)));
        reference.Invalidate();
        cache.Set("after", 2, reference.EntryOptions(TimeSpan.FromMinutes(30)));

        Assert.False(cache.TryGetValue("before", out _));
        Assert.True(cache.TryGetValue("after", out _));
    }
}

public class AdminEditInvalidatesCacheTests : IClassFixture<AuthWebAppFactory>
{
    private readonly AuthWebAppFactory _factory;

    public AdminEditInvalidatesCacheTests(AuthWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task RouteColorChange_IsVisibleImmediately_OnCachedPublicEndpoint()
    {
        int routeId;
        string token;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var route = new Route { RouteNumber = "99", Name = "Test", Color = "#111111", RouteStations = new List<RouteStation>() };
            var admin = new User { Username = "cache-admin", PasswordHash = "x", Role = "Admin" };
            db.Routes.Add(route);
            db.Users.Add(admin);
            await db.SaveChangesAsync();
            routeId = route.Id;
            // The bearer validator uses JWT_KEY resolved at startup; the test factory re-adds
            // appsettings.json afterwards, so sign with that key explicitly.
            var appConfig = scope.ServiceProvider.GetRequiredService<IConfiguration>();
            var signingConfig = new ConfigurationBuilder()
                .AddConfiguration(appConfig)
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = Environment.GetEnvironmentVariable("JWT_KEY") })
                .Build();
            token = new JwtService(signingConfig).GenerateToken(admin);
        }

        var client = _factory.CreateClient();
        async Task<string?> PublicColor()
        {
            var body = await client.GetFromJsonAsync<JsonElement>($"/api/routes/{routeId}");
            return body.GetProperty("color").GetString();
        }

        Assert.Equal("#111111", await PublicColor()); // now cached for 30 min

        var patch = new HttpRequestMessage(HttpMethod.Patch, $"/api/admin/routes/{routeId}/color")
        {
            Content = JsonContent.Create(new { color = "#222222" })
        };
        patch.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(patch)).StatusCode);

        Assert.Equal("#222222", await PublicColor());
    }
}
