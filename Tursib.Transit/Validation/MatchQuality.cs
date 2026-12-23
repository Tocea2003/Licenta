using Tursib.Transit.Network;

namespace Tursib.Transit.Validation;

/// <summary>
/// How the matcher behaved on a replay. Without a known trip none of this is accuracy: it says how
/// often a position could be placed, how steady the placement was, and whether it agrees with the
/// next stop the source reports. <see cref="CorrectTripShare"/> exists for simulated positions only.
/// </summary>
public sealed record MatchQuality
{
    public required int Vehicles { get; init; }

    /// <summary>Vehicles with at least half of their positions matched.</summary>
    public required int MostlyMatchedVehicles { get; init; }

    /// <summary>Vehicles whose line is in the network.</summary>
    public required int KnownLineVehicles { get; init; }

    public required int Positions { get; init; }

    public required IReadOnlyDictionary<MatchOutcome, int> Outcomes { get; init; }

    /// <summary>Distance from the shape of the matched trip, metres.</summary>
    public required Distribution MatchedOffsetM { get; init; }

    /// <summary>Distance from the nearest active shape of the line, matched or not, metres.</summary>
    public required Distribution AnyOffsetM { get; init; }

    public required double MatchedVehicleHours { get; init; }

    /// <summary>Trip changes that kept the vehicle on the same run (a correction, not a new trip).</summary>
    public required int MidRunTripChanges { get; init; }

    /// <summary>Changes to a trip of the other direction before the last tenth of the route.</summary>
    public required int EarlyDirectionChanges { get; init; }

    /// <summary>Share of matched positions whose trip was also held by another vehicle.</summary>
    public required double SharedTripShare { get; init; }

    public required Distribution DelaySec { get; init; }

    /// <summary>Matched positions whose reported next stop exists in the network.</summary>
    public required int StopChecked { get; init; }

    public required double StopIsNext { get; init; }

    /// <summary>The reported stop is the one just passed (the source moves on a little later than the matcher).</summary>
    public required double StopIsPrevious { get; init; }

    /// <summary>The reported stop is the matched next stop or one next to it.</summary>
    public required double StopWithinOne { get; init; }

    public required double StopOnPattern { get; init; }

    /// <summary>The reported stop is only served by the opposite direction of the line.</summary>
    public required double StopOnlyOppositeDirection { get; init; }

    /// <summary>Scheduled trips lying entirely inside the window, on the lines seen.</summary>
    public required int ScheduledTrips { get; init; }

    /// <summary>How many of them were matched for at least half of their stops.</summary>
    public required int ObservedTrips { get; init; }

    /// <summary>
    /// Share of bunching episodes that opened while the follower was held on a trip not yet due to
    /// start. Such a vehicle is either running very early or on the wrong trip, so the scheduled
    /// headway behind the episode is doubtful.
    /// </summary>
    public required double EpisodeFollowerNotDueShare { get; init; }

    /// <summary>Share of matched positions placed on the trip really driven; null without ground truth.</summary>
    public double? CorrectTripShare { get; init; }

    public static MatchQuality Compute(ReplayResult replay, ReplayMetrics metrics, TransitNetwork net,
        int fromSec, int toSec, ReplayOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(replay);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(net);
        var opt = options ?? new ReplayOptions();
        var points = replay.Points;
        var matched = points.Where(p => p.Match is not null).ToList();
        var byVehicle = points.GroupBy(p => p.Report.VehicleId).ToList();

        double hours = 0;
        int midRun = 0, earlyTurn = 0;
        foreach (var vehicle in matched.GroupBy(p => p.Report.VehicleId))
        {
            ReplayPoint? prev = null;
            foreach (var p in vehicle)
            {
                if (prev is not null && p.Report.UnixTime - prev.Report.UnixTime <= opt.MaxSampleGapSec)
                {
                    hours += (p.Report.UnixTime - prev.Report.UnixTime) / 3600.0;
                    var (a, b) = (prev.Match!, p.Match!);
                    if (a.TripId != b.TripId)
                    {
                        if (a.DirectionId != b.DirectionId)
                        {
                            if (a.Progress < 0.9) earlyTurn++;
                        }
                        else if (b.DistanceAlongM >= a.DistanceAlongM - PositionReplay.NewRunBackwardM) midRun++;
                    }
                }
                prev = p;
            }
        }

        var stopIds = net.Stops.Values.GroupBy(s => NormalizeName(s.Name)).ToDictionary(g => g.Key, g => g.Select(s => s.StopId).ToHashSet());
        var served = net.Patterns.Values.GroupBy(p => (p.RouteId, p.DirectionId))
            .ToDictionary(g => g.Key, g => g.SelectMany(p => p.StopIds).ToHashSet());
        int check = 0, next = 0, previous = 0, near = 0, onPattern = 0, opposite = 0;
        foreach (var p in matched)
        {
            if (p.Report.ReportedStop is null || !stopIds.TryGetValue(NormalizeName(p.Report.ReportedStop), out var ids)) continue;
            check++;
            var m = p.Match!;
            var pattern = net.Patterns[m.PatternId];
            if (ids.Contains(m.NextStopId)) next++;
            else if (m.NextStopIndex > 0 && ids.Contains(pattern.StopIds[m.NextStopIndex - 1])) previous++;
            if (Enumerable.Range(m.NextStopIndex - 1, 3).Any(i => i >= 0 && i < pattern.StopCount && ids.Contains(pattern.StopIds[i]))) near++;
            if (pattern.StopIds.Any(ids.Contains)) onPattern++;
            else if (!served[(m.RouteId, m.DirectionId)].Overlaps(ids)
                     && served.TryGetValue((m.RouteId, 1 - m.DirectionId), out var other) && other.Overlaps(ids)) opposite++;
        }

        var routes = points.Select(p => p.Report.RouteId).OfType<int>().ToHashSet();
        var scheduled = net.Trips.Values.Where(t => routes.Contains(t.RouteId) && t.StartSec >= fromSec && t.EndSec <= toSec).ToList();
        var seenStops = metrics.Visits.GroupBy(v => v.TripId).ToDictionary(g => g.Key, g => g.Select(v => v.StopIndex).Distinct().Count());
        var truth = matched.Where(p => p.Report.TrueTripId is not null).ToList();

        var tracks = matched.GroupBy(p => p.Report.VehicleId).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var notDue = replay.Episodes.Count(e => tracks.TryGetValue(e.FollowerVehicleId, out var track)
            && track.LastOrDefault(p => p.Report.UnixTime <= e.StartedAt) is { } at
            && at.ServiceSec < net.Trips[at.Match!.TripId].StartSec);

        return new MatchQuality
        {
            Vehicles = byVehicle.Count,
            MostlyMatchedVehicles = byVehicle.Count(v => v.Count(p => p.Match is not null) * 2 >= v.Count()),
            KnownLineVehicles = byVehicle.Count(v => v.Any(p => p.Outcome != MatchOutcome.UnknownLine)),
            Positions = points.Count,
            Outcomes = points.GroupBy(p => p.Outcome).ToDictionary(g => g.Key, g => g.Count()),
            MatchedOffsetM = Distribution.Of(matched.Select(p => p.Match!.OffsetM)),
            AnyOffsetM = Distribution.Of(points.Where(p => p.OffsetToRouteM is not null).Select(p => p.OffsetToRouteM!.Value)),
            MatchedVehicleHours = hours,
            MidRunTripChanges = midRun,
            EarlyDirectionChanges = earlyTurn,
            SharedTripShare = Share(matched.Count(p => p.TripShared), matched.Count),
            DelaySec = Distribution.Of(matched.Select(p => p.Match!.DelaySec)),
            StopChecked = check,
            StopIsNext = Share(next, check),
            StopIsPrevious = Share(previous, check),
            StopWithinOne = Share(near, check),
            StopOnPattern = Share(onPattern, check),
            StopOnlyOppositeDirection = Share(opposite, check),
            ScheduledTrips = scheduled.Count,
            ObservedTrips = scheduled.Count(t => seenStops.GetValueOrDefault(t.TripId) * 2 >= t.DepSec.Length),
            EpisodeFollowerNotDueShare = Share(notDue, replay.Episodes.Count),
            CorrectTripShare = truth.Count == 0 ? null : Share(truth.Count(p => p.Report.TrueTripId == p.Match!.TripId), truth.Count),
        };
    }

    private static double Share(int part, int whole) => whole == 0 ? 0 : (double)part / whole;

    /// <summary>Lower case, no diacritics, punctuation as spaces: sources spell stop names differently.</summary>
    public static string NormalizeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var letters = name.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ')
            .ToArray();
        return string.Join(' ', new string(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
