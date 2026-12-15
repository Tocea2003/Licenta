namespace TursibBackend.Services;

/// <summary>Per-IP fixed-window limits, bound from the "RateLimiting" configuration section.</summary>
public sealed class RateLimitSettings
{
    public const string SectionName = "RateLimiting";
    public const string AuthPolicy = "auth";

    /// <summary>Requests per minute per IP for the whole API (SignalR hubs excluded).</summary>
    public int GeneralPermitLimit { get; set; } = 300;

    /// <summary>Requests per minute per IP for login, register and Google sign-in.</summary>
    public int AuthPermitLimit { get; set; } = 10;
}
