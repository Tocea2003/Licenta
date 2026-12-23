using Tursib.Transit.Control;

namespace TursibBackend.Services.Control;

/// <summary>
/// Configuration section "Control" (env: Control__Enabled, ...): the live holding loop of stage 4C
/// (ADR-013). Off by default; it needs the event pipeline (Kafka), the twin and an MQTT broker.
/// </summary>
public sealed class ControlOptions
{
    public const string Section = "Control";

    public bool Enabled { get; set; }

    /// <summary>"threshold" or "daganzo" (ADR-010).</summary>
    public string Policy { get; set; } = HoldingPolicyFactory.Threshold;

    /// <summary>Policy parameters; null keeps the policy's default.</summary>
    public double? Alpha { get; set; }

    /// <summary>Daganzo only.</summary>
    public double? SlackSec { get; set; }

    public double? MaxHoldSec { get; set; }

    /// <summary>Act at every stop instead of the default control stops (first, 1/3 and 2/3 of the line).</summary>
    public bool AllStops { get; set; }

    public double DecisionDistanceM { get; set; } = 200;

    public double AtStopToleranceM { get; set; } = 30;

    public int MinHoldSec { get; set; } = 5;

    /// <summary>How long a command stays valid, seconds.</summary>
    public int CommandTtlSec { get; set; } = 180;

    public string MqttHost { get; set; } = "localhost";

    public int MqttPort { get; set; } = 1883;

    /// <summary>Throws on an unknown policy or a parameter it rejects, so a typo stops the start-up.</summary>
    public IHoldingPolicy CreatePolicy() => HoldingPolicyFactory.Create(Policy, Alpha, SlackSec, MaxHoldSec);

    public LiveHoldingOptions ToHoldingOptions() => new(DecisionDistanceM, AtStopToleranceM, Math.Max(1, MinHoldSec));
}
