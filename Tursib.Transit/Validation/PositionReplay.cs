using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Headways;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;

namespace Tursib.Transit.Validation;

/// <summary>
/// Replays positions through the trip matcher, the headway calculator and the bunching detector
/// the way the backend twin does, but offline and at full speed. Recorded and simulated positions
/// go through this same code, so a difference in the results comes from the data. Speed and
/// heading are derived from successive positions for both (a real feed often leaves them out).
/// </summary>
public static class PositionReplay
{
    // A trip change that puts the vehicle further back than this starts a new trajectory (as in the twin).
    internal const double NewRunBackwardM = 150;

    private sealed class Track
    {
        public PositionReport? Last;
        public GeoPoint Anchor;
        public double? HeadingDeg;
        public TripMatch? Match;
        public readonly List<(double Time, double Dist)> Canonical = [];
        public PatternMap? Map;
    }

    /// <param name="reports">Any order; replayed by time. A position not newer than the vehicle's previous one is skipped.</param>
    public static ReplayResult Run(IEnumerable<PositionReport> reports, TransitNetwork net, ServiceClock clock, ReplayOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(clock);

        var opt = options ?? new ReplayOptions();
        var matcher = new TripMatcher(opt.Matcher);
        var detector = new BunchingDetector(opt.Bunching);
        var tracks = new Dictionary<string, Track>(StringComparer.Ordinal);
        var points = new List<ReplayPoint>();
        var episodes = new List<BunchingEpisode>();
        long? nextEvaluation = null;
        long now = 0;

        foreach (var report in reports.OrderBy(r => r.UnixTime).ThenBy(r => r.VehicleId, StringComparer.Ordinal))
        {
            nextEvaluation ??= report.UnixTime + opt.HeadwayEverySec;
            while (report.UnixTime >= nextEvaluation)
            {
                Evaluate(nextEvaluation.Value);
                nextEvaluation += opt.HeadwayEverySec;
            }
            now = report.UnixTime;

            var (date, sec) = clock.At(report.UnixTime);
            if (date != net.ServiceDate) continue;

            if (!tracks.TryGetValue(report.VehicleId, out var track))
                tracks[report.VehicleId] = track = new Track { Anchor = report.Position };
            if (track.Last is { } last && report.UnixTime <= last.UnixTime) continue;

            var speedMps = track.Last is { } prev
                ? Geodesy.HaversineM(prev.Position, report.Position) / (report.UnixTime - prev.UnixTime)
                : 0;
            if (Geodesy.HaversineM(track.Anchor, report.Position) >= opt.HeadingMinMoveM)
            {
                track.HeadingDeg = Geodesy.BearingDeg(track.Anchor, report.Position);
                track.Anchor = report.Position;
            }
            track.Last = report;

            TripMatch? match = null;
            if (report.RouteId is int routeId)
            {
                match = matcher.Update(
                    new VehicleObservation(report.VehicleId, routeId, null, null, report.Position,
                        track.HeadingDeg, speedMps * 3.6, report.UnixTime),
                    net, sec);
            }

            // A tolerated miss is reported on the held trip with a far-off projection: not a usable position.
            var usable = match is not null && match.OffsetM <= opt.Matcher.MaxOffsetM ? match : null;
            var (outcome, offset) = Classify(report, usable, track.HeadingDeg, speedMps * 3.6, net, sec, opt.Matcher);
            var shared = usable is not null && tracks.Any(t => t.Key != report.VehicleId
                && t.Value.Match?.TripId == usable.TripId && report.UnixTime - t.Value.Match.UnixTime <= opt.HeadwayMaxAgeSec);

            Follow(track, usable, net);
            points.Add(new ReplayPoint(report, sec, outcome, usable, offset, shared));
        }

        if (nextEvaluation is not null) Evaluate(now);
        episodes.AddRange(detector.CloseAll(now));
        return new ReplayResult(points, episodes);

        void Evaluate(long at)
        {
            foreach (var id in tracks.Where(t => at - t.Value.Last!.UnixTime > opt.ForgetAfterSec).Select(t => t.Key).ToList())
            {
                tracks.Remove(id);
                matcher.Forget(id);
            }

            var progress = tracks
                .Where(t => t.Value is { Match: not null, Map: not null } && at - t.Value.Match.UnixTime <= opt.HeadwayMaxAgeSec)
                .Select(t => new VehicleProgress(t.Key, t.Value.Match!, t.Value.Canonical[^1].Dist))
                .ToList();
            var samples = HeadwayCalculator.Compute(progress, id => new PolylineTrajectory(tracks[id].Canonical), net, at);
            episodes.AddRange(detector.Evaluate(samples, at).Where(e => e.EndedAt is not null));
        }
    }

    /// <summary>Extends the vehicle's trajectory on the canonical pattern, or starts a new one for a new run.</summary>
    private static void Follow(Track track, TripMatch? match, TransitNetwork net)
    {
        if (match is null)
        {
            track.Match = null;
            return;
        }
        var previous = track.Match;
        var map = previous?.PatternId == match.PatternId ? track.Map : CanonicalMapper.MapFor(match, net);
        if (previous is null || previous.PatternId != match.PatternId
            || (previous.TripId != match.TripId && match.DistanceAlongM < previous.DistanceAlongM - NewRunBackwardM))
            track.Canonical.Clear();
        track.Match = match;
        track.Map = map;
        if (map is not null) track.Canonical.Add((match.UnixTime, map.ToCanonical(match.DistanceAlongM)));
    }

    private static (MatchOutcome Outcome, double? OffsetM) Classify(PositionReport report, TripMatch? match,
        double? heading, double speedKmh, TransitNetwork net, int sec, MatcherOptions opt)
    {
        if (report.RouteId is not int routeId || net.TripsFor(routeId).Count == 0) return (MatchOutcome.UnknownLine, null);

        var shapes = net.TripsFor(routeId)
            .Where(t => sec >= t.StartSec - opt.EarlyWindowSec && sec <= t.EndSec + opt.LateWindowSec)
            .Select(t => net.ShapeOf(net.PatternOf(t)))
            .DistinctBy(s => s.ShapeId)
            .ToList();
        if (shapes.Count == 0) return (match is null ? MatchOutcome.OutsideSchedule : MatchOutcome.Matched, null);

        var projections = shapes.Select(s => (Shape: s, Proj: s.Project(report.Position))).ToList();
        var nearest = projections.Min(p => p.Proj.OffsetM);
        if (match is not null) return (MatchOutcome.Matched, nearest);
        if (nearest > opt.MaxOffsetM) return (MatchOutcome.OffRoute, nearest);

        var headingFits = heading is not double h || speedKmh <= 5 || projections.Any(p =>
            p.Shape.LocalMinima(report.Position, opt.MaxOffsetM)
                .Any(m => Geodesy.AngleDiffDeg(h, m.BearingDeg) <= opt.MaxHeadingDiffDeg));
        return (headingFits ? MatchOutcome.Unsettled : MatchOutcome.WrongHeading, nearest);
    }
}
