using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TursibBackend.Data;

namespace TursibBackend.Services.Availability;

/// <summary>Set once the migrations are applied and the admin account is bootstrapped.</summary>
public sealed class DatabaseState
{
    private volatile bool _ready;

    public bool IsReady => _ready;

    public void MarkReady() => _ready = true;
}

public sealed class DatabaseStartupOptions
{
    public const string Section = "Database";

    /// <summary>How long startup waits for the first attempt before the API starts listening anyway.</summary>
    public double StartupWaitSeconds { get; set; } = 30;

    /// <summary>Pause after the first failed attempt; doubles up to <see cref="RetryMaxDelaySeconds"/>.</summary>
    public double RetryInitialDelaySeconds { get; set; } = 2;

    public double RetryMaxDelaySeconds { get; set; } = 60;
}

/// <summary>
/// Applies the migrations and bootstraps the admin account, retrying until it works, so an
/// unreachable database (for example a paused Supabase project) does not stop the process.
/// Registered first: with a reachable database everything is done before the other hosted
/// services start and before the server listens. Otherwise the API starts without it and
/// <see cref="DatabaseUnavailableMiddleware"/> answers 503 until this succeeds.
/// </summary>
public class DatabaseInitializer : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly DatabaseState _state;
    private readonly DatabaseStartupOptions _options;
    private readonly ILogger<DatabaseInitializer> _logger;
    private readonly TaskCompletionSource _firstAttempt = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public DatabaseInitializer(IServiceScopeFactory scopes, DatabaseState state,
        IOptions<DatabaseStartupOptions> options, ILogger<DatabaseInitializer> logger)
    {
        _scopes = scopes;
        _state = state;
        _options = options.Value;
        _logger = logger;
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await base.StartAsync(cancellationToken);

        var wait = Task.Delay(TimeSpan.FromSeconds(_options.StartupWaitSeconds), cancellationToken);
        if (await Task.WhenAny(_firstAttempt.Task, wait) == wait && !cancellationToken.IsCancellationRequested)
            _logger.LogWarning("Database not ready after {Sec}s; starting without it", _options.StartupWaitSeconds);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The first attempt must not run inside StartAsync, or the wait above could not end it
        await Task.Yield();

        var delay = TimeSpan.FromSeconds(_options.RetryInitialDelaySeconds);
        var maxDelay = TimeSpan.FromSeconds(_options.RetryMaxDelaySeconds);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await InitializeAsync(stoppingToken);
                _state.MarkReady();
                _firstAttempt.TrySetResult();
                _logger.LogInformation("Database ready");
                return;
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _firstAttempt.TrySetResult();
                _logger.LogError(ex, "Database initialization failed; retrying in {Sec}s", delay.TotalSeconds);
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            delay = delay * 2 < maxDelay ? delay * 2 : maxDelay;
        }
    }

    /// <summary>One attempt; safe to repeat.</summary>
    protected virtual async Task InitializeAsync(CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Migrations only apply to relational providers (tests use InMemory)
        if (db.Database.IsRelational())
            await db.Database.MigrateAsync(ct);

        await BootstrapAdminAsync(db, ct);
    }

    /// <summary>Bootstrap admin account from environment (only if no admin exists yet).</summary>
    private static async Task BootstrapAdminAsync(ApplicationDbContext db, CancellationToken ct)
    {
        var adminUsername = Environment.GetEnvironmentVariable("ADMIN_USERNAME");
        var adminPassword = Environment.GetEnvironmentVariable("ADMIN_PASSWORD");
        if (string.IsNullOrWhiteSpace(adminUsername) || string.IsNullOrWhiteSpace(adminPassword)
            || await db.Users.AnyAsync(u => u.Role == "Admin", ct))
            return;

        var existing = await db.Users.FirstOrDefaultAsync(u => u.Username == adminUsername, ct);
        if (existing != null)
        {
            existing.Role = "Admin";
            existing.PasswordHash = BCrypt.Net.BCrypt.HashPassword(adminPassword);
        }
        else
        {
            db.Users.Add(new TursibBackend.Models.User
            {
                Username = adminUsername,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(adminPassword),
                Role = "Admin"
            });
        }
        await db.SaveChangesAsync(ct);
    }
}
