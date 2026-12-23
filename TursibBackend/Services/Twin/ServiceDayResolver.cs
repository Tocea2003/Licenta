using Tursib.Transit.Matching;
using Tursib.Transit.Network;

namespace TursibBackend.Services.Twin;

/// <summary>
/// GTFS writes a trip that runs past midnight as 24:xx of the previous service day, so just after
/// midnight a bus on the road belongs to yesterday's network, not to today's.
/// </summary>
public static class ServiceDayResolver
{
    /// <summary>Later than this after midnight, yesterday's trips are not looked at any more.</summary>
    public const int LateHorizonSec = 3 * 3600;

    private const int DaySec = 86_400;

    /// <summary>
    /// True when at <paramref name="serviceSec"/> seconds after midnight the route still has a trip of
    /// yesterday under way (or running late) and none of today's is due yet.
    /// </summary>
    public static bool BelongsToPreviousDay(TransitNetwork today, TransitNetwork previous, int routeId,
        int serviceSec, MatcherOptions options)
    {
        bool Due(TransitNetwork net, int sec) => net.TripsFor(routeId)
            .Any(t => sec >= t.StartSec - options.EarlyWindowSec && sec <= t.EndSec + options.LateWindowSec);

        return serviceSec < LateHorizonSec && Due(previous, serviceSec + DaySec) && !Due(today, serviceSec);
    }
}
