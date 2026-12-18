using Tursib.Transit.Headways;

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

    /// <summary>How often headways are evaluated for bunching, seconds (at least <see cref="EvaluateEverySec"/>; rounded up to a tick).</summary>
    public int BunchingEvaluateEverySec { get; set; } = 10;

    /// <summary>A vehicle whose last position is older than this is left out of headway pairing, seconds.</summary>
    public int HeadwayMaxAgeSec { get; set; } = 60;

    /// <summary>Time headway / scheduled headway below this is a warning.</summary>
    public double BunchingWarningRatio { get; set; } = 0.5;

    /// <summary>Time headway / scheduled headway below this is bunched.</summary>
    public double BunchingBunchedRatio { get; set; } = 0.25;

    /// <summary>Two vehicles closer than this are bunched whatever the ratio, metres.</summary>
    public double BunchingAbsoluteDistanceM { get; set; } = 150;

    /// <summary>Consecutive bad evaluations before an episode opens.</summary>
    public int BunchingOpenAfter { get; set; } = 2;

    /// <summary>An open episode recovers only above this ratio.</summary>
    public double BunchingCloseRatio { get; set; } = 0.6;

    /// <summary>Consecutive recovered evaluations before an episode closes.</summary>
    public int BunchingCloseAfter { get; set; } = 2;

    public BunchingOptions ToBunchingOptions() => new(
        BunchingWarningRatio, BunchingBunchedRatio, BunchingAbsoluteDistanceM,
        Math.Max(1, BunchingOpenAfter), BunchingCloseRatio, Math.Max(1, BunchingCloseAfter));
}
