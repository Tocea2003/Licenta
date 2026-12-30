using System.Globalization;
using System.Text.Json;

namespace Tursib.Transit.Control.Learning;

/// <summary>
/// What the learning agent sees when a bus is ready to leave a control stop. Headways are divided
/// by the scheduled one, so one policy serves lines with different frequencies.
/// </summary>
/// <param name="Stage">0 = first stop, 1 = the control stop near 1/3 of the line, 2 = the one near 2/3.</param>
/// <param name="Forward">Gap to the bus ahead / scheduled gap.</param>
/// <param name="Behind">Estimated gap to the bus behind / scheduled gap to the bus ahead (the timetable gap until it is on the road).</param>
/// <param name="BehindKnown">Whether <paramref name="Behind"/> is observed.</param>
/// <param name="Delay">Lateness against the timetable / scheduled gap.</param>
/// <param name="HeadwaySec">The scheduled gap to the bus ahead, H.</param>
/// <param name="ScheduledBehind">Scheduled gap to the bus behind / H.</param>
public readonly record struct HoldingState(
    int Stage, double Forward, double Behind, bool BehindKnown, double Delay, double HeadwaySec, double ScheduledBehind)
{
    /// <summary>Null when headway control does not apply: no bus ahead, or no scheduled gap to it (as for the classical policies).</summary>
    public static HoldingState? From(HoldingContext ctx, bool useFollower)
    {
        if (ctx.ForwardHeadwaySec is not double forward || !(ctx.ScheduledHeadwaySec > 0)) return null;
        var h = ctx.ScheduledHeadwaySec;
        var scheduledBehind = ctx.ScheduledFollowerGapSec > 0 ? ctx.ScheduledFollowerGapSec : h;
        var known = useFollower && ctx.FollowerGapSec is not null;
        var behind = !useFollower ? h : known ? ctx.FollowerGapSec!.Value : scheduledBehind;
        var stage = ctx.Progress < 1.0 / 6 ? 0 : ctx.Progress < 0.5 ? 1 : 2;
        return new HoldingState(stage, Math.Clamp(forward / h, 0, 3), Math.Clamp(behind / h, 0, 3), known,
            Math.Clamp(ctx.DelaySec / h, -1, 2), h, Math.Clamp(scheduledBehind / h, 0, 3));
    }
}

/// <summary>
/// The action-value function Q(s, a) of the holding agent: expected cost, in scheduled headways, of holding
/// <c>a</c> seconds in state <c>s</c> and acting greedily afterwards. It is linear in quadratic
/// features, because the waiting cost of a gap is itself quadratic in the gap; the weights are
/// learned by <see cref="HoldingTrainer"/>.
/// <para>
/// Features 15-18 (the timetable itself) do not change which hold is cheapest. They are
/// there because a hold is measured against H: without them a short H, which goes with large ratios
/// and with its own level of cost, would be mistaken for an effect of holding.
/// </para>
/// </summary>
public sealed record HoldingQModel(double TripTimeWeight, bool UseFollower, double MaxHoldSec, double StepSec, double[][] Weights)
{
    public const int StageCount = 3;
    public const int FeatureCount = 26;

    /// <summary>Features of (state, action); <paramref name="holdRatio"/> is the hold over the scheduled headway.</summary>
    public static void Features(HoldingState s, double holdRatio, Span<double> x)
    {
        double f = s.Forward - 1, b = s.Behind - 1, k = s.BehindKnown ? 1 : 0, d = s.Delay, a = holdRatio;
        x[0] = 1; x[1] = f; x[2] = b; x[3] = f * f; x[4] = b * b; x[5] = f * b; x[6] = d; x[7] = k; x[8] = k * b;
        x[9] = a; x[10] = a * f; x[11] = a * b; x[12] = a * d; x[13] = a * k * b; x[14] = a * a;
        double g = 300 / s.HeadwaySec, r = s.ScheduledBehind - 1;
        x[15] = g; x[16] = g * g; x[17] = r; x[18] = r * r;
        // Kinks where a gap turns short: a close bus ahead or behind behaves differently from a merely uneven gap.
        double p = Math.Max(0, 0.6 - s.Forward), n = Math.Max(0, 0.6 - s.Behind);
        x[19] = p; x[20] = n; x[21] = a * p; x[22] = a * n; x[23] = a * a * p; x[24] = a * a * n; x[25] = a * k;
    }

    public double Cost(HoldingState s, double holdRatio)
    {
        Span<double> x = stackalloc double[FeatureCount];
        Features(s, holdRatio, x);
        var w = Weights[s.Stage];
        double q = 0;
        for (var i = 0; i < FeatureCount; i++) q += w[i] * x[i];
        return q;
    }

    /// <summary>The cheapest hold on the action grid (ties: the shortest) and its cost.</summary>
    public (double HoldSec, double Cost) Best(HoldingState s)
    {
        double bestHold = 0, bestCost = Cost(s, 0);
        for (var hold = StepSec; hold <= MaxHoldSec + 1e-9; hold += StepSec)
        {
            var cost = Cost(s, hold / s.HeadwaySec);
            if (cost < bestCost - 1e-9) (bestHold, bestCost) = (hold, cost);
        }
        return (bestHold, bestCost);
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static HoldingQModel FromJson(string json)
    {
        var m = JsonSerializer.Deserialize<HoldingQModel>(json, Json) ?? throw new InvalidDataException("Empty holding model.");
        if (m.Weights is not { Length: StageCount } || m.Weights.Any(w => w is not { Length: FeatureCount } || w.Any(v => !double.IsFinite(v)))
            || !(m.StepSec > 0) || !(m.MaxHoldSec >= 0))
            throw new InvalidDataException($"A holding model needs {StageCount} x {FeatureCount} finite weights and a positive step.");
        return m;
    }
}

/// <summary>Holds a bus as the learned Q-function finds cheapest. Deterministic once trained.</summary>
public sealed class LearnedHoldingPolicy(HoldingQModel model) : IHoldingPolicy
{
    public HoldingQModel Model { get; } = model ?? throw new ArgumentNullException(nameof(model));

    public string Name => string.Create(CultureInfo.InvariantCulture,
        $"rl(w={Model.TripTimeWeight:0.##},max={Model.MaxHoldSec:0}s{(Model.UseFollower ? "" : ",forward only")})");

    public double HoldSeconds(HoldingContext ctx) =>
        HoldingState.From(ctx, Model.UseFollower) is { } s ? Model.Best(s).HoldSec : 0;
}
