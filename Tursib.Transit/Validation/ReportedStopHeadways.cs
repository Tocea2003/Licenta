using Tursib.Transit.Headways;
using Tursib.Transit.Network;

namespace Tursib.Transit.Validation;

/// <summary>
/// Headways read only from the stop names the source reports, without the trip matcher: a vehicle
/// passes a stop when its reported next stop changes from that stop to another. An independent
/// check of the headways that come out of the matched trajectories.
/// </summary>
public static class ReportedStopHeadways
{
    /// <summary>Per route: mean over intermediate stops of the headway CV (stops with at least 3 headways; NaN when there is none), and the headway count.</summary>
    public static IReadOnlyDictionary<int, (double Cv, int Headways)> CvByRoute(IEnumerable<PositionReport> reports, TransitNetwork net)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(net);

        // Stop names per route, without terminals: buses wait there, so a change of name is not a pass.
        var inner = net.Patterns.Values.GroupBy(p => p.RouteId).ToDictionary(g => g.Key, g =>
        {
            var terminals = g.SelectMany(p => new[] { p.StopIds[0], p.StopIds[^1] }).ToHashSet();
            return g.SelectMany(p => p.StopIds).Where(id => !terminals.Contains(id))
                .Select(id => MatchQuality.NormalizeName(net.Stops[id].Name)).ToHashSet();
        });

        var passes = new Dictionary<(int RouteId, string Stop), List<(string Vehicle, double At)>>();
        foreach (var vehicle in reports.Where(r => r.RouteId is not null && r.ReportedStop is not null).GroupBy(r => r.VehicleId))
        {
            PositionReport? previous = null;
            foreach (var r in vehicle.OrderBy(r => r.UnixTime))
            {
                if (previous is not null && previous.RouteId == r.RouteId && previous.ReportedStop != r.ReportedStop)
                {
                    var stop = MatchQuality.NormalizeName(previous.ReportedStop!);
                    if (inner.TryGetValue(r.RouteId!.Value, out var names) && names.Contains(stop))
                    {
                        var key = (r.RouteId.Value, stop);
                        if (!passes.TryGetValue(key, out var list)) passes[key] = list = [];
                        if (!list.Any(p => p.Vehicle == vehicle.Key && r.UnixTime - p.At < ReplayMetrics.SameVisitSec))
                            list.Add((vehicle.Key, r.UnixTime));
                    }
                }
                previous = r;
            }
        }

        return passes.GroupBy(p => p.Key.RouteId).ToDictionary(g => g.Key, g =>
        {
            var gaps = g.Select(p => ReplayMetrics.Gaps(p.Value.Select(x => x.At))).ToList();
            var cvs = gaps.Where(x => x.Count >= 3).Select(x => HeadwayStats.Cv(x)).ToList();
            return (cvs.Count > 0 ? cvs.Average() : double.NaN, gaps.Sum(x => x.Count));
        });
    }
}
