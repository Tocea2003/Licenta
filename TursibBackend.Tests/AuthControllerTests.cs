using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TursibBackend.Data;
using TursibBackend.Models;
using Xunit;

namespace TursibBackend.Tests;

/// <summary>
/// Integration tests for AuthController using WebApplicationFactory with an
/// in-memory database. Each test class instance gets its own isolated database.
/// </summary>
public class AuthControllerTests : IClassFixture<AuthWebAppFactory>
{
    private readonly HttpClient _client;

    public AuthControllerTests(AuthWebAppFactory factory)
    {
        _client = factory.CreateClient();
    }

    // ── POST /api/auth/register ───────────────────────────────────────────────

    [Fact]
    public async Task Register_Returns201_WithValidCredentials()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "newuser",
            password = "password123"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Register_ReturnsUserDetails_WithoutPasswordHash()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "detailuser",
            password = "password123"
        });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.TryGetProperty("username", out _), "Response should contain 'username'");
        Assert.True(body.TryGetProperty("role", out _), "Response should contain 'role'");
        Assert.False(body.TryGetProperty("passwordHash", out _), "Response must not expose passwordHash");
    }

    [Fact]
    public async Task Register_Returns400_WhenUsernameIsTooShort()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "ab",   // < 3 chars
            password = "password123"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_Returns400_WhenPasswordIsTooShort()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "validuser",
            password = "12345"  // < 6 chars
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_Returns400_WhenUsernameAlreadyExists()
    {
        // First registration
        await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "duplicateuser",
            password = "password123"
        });

        // Second registration with same username
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "duplicateuser",
            password = "differentpassword"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_NeverGrantsAdminRole()
    {
        // Public registration must never create an Admin, even on an empty database
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "firstadmin",
            password = "password123"
        });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("User", body.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Register_SecondUser_ReceivesUserRole()
    {
        await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "firstadmin2",
            password = "password123"
        });

        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "regularuser",
            password = "password123"
        });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("User", body.GetProperty("role").GetString());
    }

    // ── POST /api/auth/login ──────────────────────────────────────────────────

    [Fact]
    public async Task Login_Returns200_WithCorrectCredentials()
    {
        await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "loginuser",
            password = "correctpassword"
        });

        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "loginuser",
            password = "correctpassword"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_ReturnsToken_OnSuccess()
    {
        await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "tokenuser",
            password = "correctpassword"
        });

        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "tokenuser",
            password = "correctpassword"
        });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var token = body.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.Equal(3, token!.Split('.').Length);
    }

    [Fact]
    public async Task Login_Returns401_WithWrongPassword()
    {
        await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "wrongpassuser",
            password = "correctpassword"
        });

        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "wrongpassuser",
            password = "wrongpassword"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_Returns401_ForNonExistentUsername()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "ghostuser",
            password = "anypassword"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_ResponseContainsUsernameAndRole()
    {
        await _client.PostAsJsonAsync("/api/auth/register", new
        {
            username = "infouser",
            password = "correctpassword"
        });

        var response = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "infouser",
            password = "correctpassword"
        });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("infouser", body.GetProperty("username").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("role").GetString()));
    }
}

/// <summary>
/// Custom WebApplicationFactory that replaces the SQLite database with an
/// isolated in-memory database for each test class instance.
/// </summary>
public class AuthWebAppFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // Remove ALL DbContext-related registrations (SQLite provider + options)
            var descriptorsToRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>)
                         || d.ServiceType == typeof(DbContextOptions)
                         || d.ServiceType.FullName?.Contains("EntityFrameworkCore") == true)
                .ToList();
            foreach (var d in descriptorsToRemove)
                services.Remove(d);

            // Add in-memory database
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(_dbName));

            // Ensure the database is created
            var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.EnsureCreated();
        });

        // The auth tests send more than the production 10 logins/min from one client
        builder.UseSetting("RateLimiting:AuthPermitLimit", "1000");
        builder.UseSetting("RateLimiting:GeneralPermitLimit", "1000");

        // Set JWT config via environment for tests (avoids Microsoft.Extensions.Configuration.Memory dependency)
        Environment.SetEnvironmentVariable("JWT_KEY", "integration-test-key-that-is-long-enough-for-hs256!");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddJsonFile("appsettings.json", optional: true);
            config.AddEnvironmentVariables();
        });
    }
}
