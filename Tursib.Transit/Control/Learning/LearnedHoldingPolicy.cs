using System.Globalization;
using System.Text.Json;

namespace Tursib.Transit.Control.Learning;

/// <summary>
/// The parameters of a learned holding policy. At each control stop the hold is
/// <c>H · (g0 + g1·(1 − h/H) + g2·e + g3·d/H)</c>, clamped to [0, max]: H is the scheduled gap to
/// the bus ahead, h the actual one, <c>e</c> how much wider than scheduled the gap to the bus behind is
/// (over H; 0 while that bus is not on the road) and <c>d</c> the delay. Threshold holding is
/// <c>g = (α − 1, 1, 0, 0)</c> and Daganzo's rule without slack <c>g = (0, α, 0, 0)</c>, so both are
/// policies the learner could find.
/// </summary>
/// <param name="TripTimeWeight">The w of the objective "mean wait + w · mean trip time" it was trained for.</param>
/// <param name="UseFollower">False when the bus behind was hidden from the agent (g2 is then unused).</param>
/// <param name="Gains">One row per stage: the first stop, the control stop near 1/3 of the line, the one near 2/3.</param>
public sealed record LearnedHoldingModel(double TripTimeWeight, bool UseFollower, double MaxHoldSec, double[][] Gains)
{
    public const int StageCount = 3;
    public const int GainCount = 4;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static LearnedHoldingModel FromJson(string json)
    {
        var m = JsonSerializer.Deserialize<LearnedHoldingModel>(json, Json) ?? throw new InvalidDataException("Empty holding model.");
        if (m.Gains is not { Length: StageCount } || m.Gains.Any(g => g is not { Length: GainCount } || !g.All(double.IsFinite)) || !(m.MaxHoldSec >= 0))
            throw new InvalidDataException($"A holding model needs {StageCount} x {GainCount} finite gains and a maximum hold.");
        return m;
    }
}

/// <summary>A holding policy whose parameters were learned in the simulator (<see cref="HoldingTrainer"/>).</summary>
public sealed class LearnedHoldingPolicy(LearnedHoldingModel model) : IHoldingPolicy
{
    public LearnedHoldingModel Model { get; } = model ?? throw new ArgumentNullException(nameof(model));

    public string Name => string.Create(CultureInfo.InvariantCulture,
        $"rl(w={Model.TripTimeWeight:0.##},max={Model.MaxHoldSec:0}s{(Model.UseFollower ? "" : ",forward only")})");

    public double HoldSeconds(HoldingContext ctx)
    {
        // As for the classical policies: no bus ahead or no scheduled gap to it, no control.
        if (ctx.ForwardHeadwaySec is not double forward || !(ctx.ScheduledHeadwaySec > 0)) return 0;
        var h = ctx.ScheduledHeadwaySec;
        var g = Model.Gains[ctx.Progress < 1.0 / 6 ? 0 : ctx.Progress < 0.5 ? 1 : 2];
        var behind = Model.UseFollower && ctx.FollowerGapSec is double gap && ctx.ScheduledFollowerGapSec > 0
            ? Math.Clamp((gap - ctx.ScheduledFollowerGapSec) / h, -2, 2) : 0;
        var ratio = g[0] + g[1] * (1 - Math.Min(forward / h, 3)) + g[2] * behind + g[3] * Math.Clamp(ctx.DelaySec / h, -1, 2);
        return Math.Clamp(h * ratio, 0, Model.MaxHoldSec);
    }
}
