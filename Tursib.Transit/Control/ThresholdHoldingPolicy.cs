using System.Globalization;

namespace Tursib.Transit.Control;

/// <summary>
/// Forward-headway threshold holding: a vehicle is held until it is at least
/// <c>alpha · H</c> behind the vehicle ahead, where <c>H</c> is the scheduled headway.
/// <c>hold = clamp(alpha·H − forwardHeadway, 0, maxHoldSec)</c>. A vehicle that is already
/// far enough behind is not held; a bunched follower is held just long enough to restore the
/// gap (up to the cap). Nothing is held without a forward headway (first vehicle of the run)
/// or without a scheduled headway.
/// </summary>
public sealed class ThresholdHoldingPolicy : IHoldingPolicy
{
    public ThresholdHoldingPolicy(double alpha = 0.8, double maxHoldSec = 120)
    {
        if (alpha < 0) throw new ArgumentOutOfRangeException(nameof(alpha));
        if (maxHoldSec < 0) throw new ArgumentOutOfRangeException(nameof(maxHoldSec));
        Alpha = alpha;
        MaxHoldSec = maxHoldSec;
    }

    public double Alpha { get; }

    public double MaxHoldSec { get; }

    public string Name => string.Create(CultureInfo.InvariantCulture, $"threshold(alpha={Alpha:0.##},max={MaxHoldSec:0}s)");

    public double HoldSeconds(HoldingContext ctx)
    {
        if (ctx.ForwardHeadwaySec is not double forward || !(ctx.ScheduledHeadwaySec > 0)) return 0;
        return Math.Clamp(Alpha * ctx.ScheduledHeadwaySec - forward, 0, MaxHoldSec);
    }
}
