namespace TursibBackend.Services.Twin;

/// <summary>
/// Configuration section "Twin". The twin runs inside the backend and only when the event
/// pipeline (Kafka) is configured as well, so production on Render keeps running on Firebase
/// (no Kafka → no consumer → no twin).
/// </summary>
public sealed class TwinOptions
{
    public const string Section = "Twin";

    /// <summary>Set to false to keep the Kafka live feed but switch the twin off.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How often matched state is pushed to SignalR and pruned, seconds.</summary>
    public int EvaluateEverySec { get; set; } = 2;

    /// <summary>
    /// Shifts the service clock, same meaning as the simulator's SIM_CLOCK_OFFSET_MIN, so a
    /// night-time demo can replay a daytime schedule. Applied by the shared <c>ServiceClock</c>.
    /// </summary>
    public int ClockOffsetMinutes { get; set; }

    /// <summary>How much of each vehicle's time–distance trajectory to keep, minutes (Marey chart).</summary>
    public int TrajectoryMinutes { get; set; } = 120;

    /// <summary>One trajectory sample is kept at most this often per vehicle, seconds.</summary>
    public int TrajectorySampleSeconds { get; set; } = 5;
}
