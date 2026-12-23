namespace Tursib.Transit.Control;

/// <summary>Builds a configured holding policy by name (live control, stage 4C).</summary>
public static class HoldingPolicyFactory
{
    public const string Threshold = "threshold";
    public const string Daganzo = "daganzo";

    /// <summary>Null parameters keep the defaults of the policy (those of the stage-4B experiments).</summary>
    public static IHoldingPolicy Create(string name, double? alpha = null, double? slackSec = null, double? maxHoldSec = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().ToLowerInvariant() switch
        {
            Threshold => new ThresholdHoldingPolicy(alpha ?? 0.8, maxHoldSec ?? 120),
            Daganzo => new DaganzoHoldingPolicy(slackSec ?? 60, alpha ?? 0.6, maxHoldSec ?? 180),
            _ => throw new ArgumentException($"Unknown holding policy '{name}' (use {Threshold} or {Daganzo}).", nameof(name))
        };
    }
}
