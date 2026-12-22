namespace TursibBackend.Services.Availability;

/// <summary>
/// Answers 503 instead of failing: for every /api request until <see cref="DatabaseState.IsReady"/>,
/// and afterwards for a request that hit a database that cannot be reached. Health, /metrics,
/// GTFS-Realtime and the SignalR hub are not held back.
/// </summary>
public sealed class DatabaseUnavailableMiddleware(
    RequestDelegate next, DatabaseState state, ILogger<DatabaseUnavailableMiddleware> logger)
{
    public const string ErrorCode = "database_unavailable";
    public const string Message = "The database is temporarily unavailable. Please try again in a moment.";
    private const int RetryAfterSeconds = 30;

    public async Task InvokeAsync(HttpContext context)
    {
        if (!state.IsReady && context.Request.Path.StartsWithSegments("/api"))
        {
            await WriteAsync(context);
            return;
        }

        try
        {
            await next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted && DatabaseErrors.IsUnavailable(ex))
        {
            logger.LogError(ex, "Database unavailable while handling {Method} {Path}",
                context.Request.Method, context.Request.Path);
            await WriteAsync(context);
        }
    }

    private static Task WriteAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsJsonAsync(new { error = ErrorCode, message = Message });
    }
}
