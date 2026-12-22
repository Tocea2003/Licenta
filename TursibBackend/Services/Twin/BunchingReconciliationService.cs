namespace TursibBackend.Services.Twin;

/// <summary>
/// Runs once at startup, before <see cref="TwinService"/> (registered ahead of it): closes bunching
/// episodes that a previous run left open (see <see cref="BunchingRecorder.CloseOrphansAsync"/>).
/// Registered only when the twin is on. Never blocks or fails the host for long: the work is
/// bounded by <see cref="Timeout"/> (a slow or unreachable database is abandoned, and the rows
/// stay open until the next start); other errors are swallowed by the recorder.
/// </summary>
public sealed class BunchingReconciliationService : IHostedService
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly BunchingRecorder _recorder;
    private readonly ILogger<BunchingReconciliationService> _logger;

    public BunchingReconciliationService(BunchingRecorder recorder, ILogger<BunchingReconciliationService> logger)
    {
        _recorder = recorder;
        _logger = logger;
    }

    /// <summary>Upper bound on the time StartAsync may take.</summary>
    public TimeSpan Timeout { get; init; } = DefaultTimeout;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(Timeout);
        try
        {
            await _recorder.CloseOrphansAsync(DateTimeOffset.UtcNow, cts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Closing orphaned bunching episodes timed out after {Sec}s; skipped for this run", Timeout.TotalSeconds);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
