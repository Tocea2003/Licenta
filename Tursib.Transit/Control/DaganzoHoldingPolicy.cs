using System.Globalization;

namespace Tursib.Transit.Control;

/// <summary>
/// Headway-based holding in the spirit of Daganzo (2009, "A headway-based approach to
/// eliminate bus bunching"): the vehicle's departure is pushed to
/// <c>d = max(0, slack + alpha·(H − forwardHeadway))</c> seconds after it is ready, clamped
/// to <c>maxHoldSec</c>. The <c>slack</c> term is the price of control — even a vehicle exactly
/// on headway is held <c>slack</c> seconds so that there is always room to shorten the gap of
/// a late vehicle; <c>alpha</c> is the feedback gain on the headway error. Nothing is held
/// without a forward headway or a scheduled headway.
/// </summary>
public sealed class DaganzoHoldingPolicy : IHoldingPolicy
{
    public DaganzoHoldingPolicy(double slackSec = 60, double alpha = 0.6, double maxHoldSec = 180)
    {
        if (slackSec < 0) throw new ArgumentOutOfRangeException(nameof(slackSec));
        if (alpha < 0) throw new ArgumentOutOfRangeException(nameof(alpha));
        if (maxHoldSec < 0) throw new ArgumentOutOfRangeException(nameof(maxHoldSec));
        SlackSec = slackSec;
        Alpha = alpha;
        MaxHoldSec = maxHoldSec;
    }

    public double SlackSec { get; }

    public double Alpha { get; }

    public double MaxHoldSec { get; }

    public string Name => string.Create(CultureInfo.InvariantCulture,
        $"daganzo(slack={SlackSec:0}s,alpha={Alpha:0.##},max={MaxHoldSec:0}s)");

    public double HoldSeconds(HoldingContext ctx)
    {
        if (ctx.ForwardHeadwaySec is not double forward || !(ctx.ScheduledHeadwaySec > 0)) return 0;
        var raw = SlackSec + Alpha * (ctx.ScheduledHeadwaySec - forward);
        return Math.Clamp(raw, 0, MaxHoldSec);
    }
}
