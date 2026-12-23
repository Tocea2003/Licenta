using Tursib.Transit.Geometry;
using Tursib.Transit.Network;

namespace Tursib.Transit.Matching;

/// <summary>
/// One live position report for a vehicle. <paramref name="DeclaredTripId"/> is the trip id the
/// vehicle (or its AVL feed) claims to be running, when it supplies one; the matcher checks it
/// against the geometry before trusting it. <paramref name="ServiceSec"/> is computed by the
/// caller from <paramref name="UnixTime"/> with a <see cref="Gtfs.ServiceClock"/>.
/// </summary>
public sealed record VehicleObservation(
    string VehicleId,
    int RouteId,
    int? DirectionId,
    string? DeclaredTripId,
    GeoPoint Position,
    double? HeadingDeg,
    double SpeedKmh,
    long UnixTime);

/// <summary>How a <see cref="TripMatch"/> was arrived at.</summary>
public enum MatchMethod
{
    /// <summary>The vehicle's declared trip id was accepted (its geometry checked out).</summary>
    Declared,

    /// <summary>No usable declared trip; the trip was inferred from position, heading and schedule.</summary>
    Inferred
}

/// <summary>
/// A vehicle matched to a scheduled trip and a position along that trip's shape.
/// </summary>
/// <param name="DistanceAlongM">Distance of the vehicle along the pattern's shape, metres.</param>
/// <param name="ShapeLengthM">Length of the pattern's shape, metres.</param>
/// <param name="NextStopIndex">Index (in the pattern) of the next stop the vehicle will reach.</param>
/// <param name="NextStopId">Stop id of that next stop.</param>
/// <param name="DelaySec">Smoothed delay against the schedule, seconds (positive = late).</param>
/// <param name="OffsetM">How far the reported position was from the shape, metres.</param>
public sealed record TripMatch(
    string VehicleId,
    string TripId,
    int RouteId,
    int DirectionId,
    string PatternId,
    double DistanceAlongM,
    double ShapeLengthM,
    int NextStopIndex,
    int NextStopId,
    double DelaySec,
    double OffsetM,
    MatchMethod Method,
    long UnixTime)
{
    /// <summary>Fraction of the shape travelled, in [0, 1].</summary>
    public double Progress => ShapeLengthM > 0 ? DistanceAlongM / ShapeLengthM : 0;
}

/// <summary>
/// Tuning of the trip matcher.
/// </summary>
/// <param name="MaxOffsetM">A projection further than this from the shape fails the spatial gate.</param>
/// <param name="MaxHeadingDiffDeg">Allowed difference between the reported heading and the shape bearing (checked only when moving).</param>
/// <param name="EarlyWindowSec">How long before a trip's scheduled start it becomes a candidate.</param>
/// <param name="LateWindowSec">How long after a trip's scheduled end it stays a candidate.</param>
/// <param name="SwitchMarginSec">A challenger must beat the held trip's score by at least this to count.</param>
/// <param name="SwitchConfirmations">Consecutive observations a challenger must win before the match switches.</param>
/// <param name="LostAfterMisses">Consecutive gate failures on the held trip before the vehicle is declared lost.</param>
/// <param name="DelayAlpha">Weight of the newest delay sample in the EMA (0..1).</param>
public sealed record MatcherOptions(
    double MaxOffsetM = 60,
    double MaxHeadingDiffDeg = 75,
    int EarlyWindowSec = 900,
    int LateWindowSec = 1800,
    double SwitchMarginSec = 120,
    int SwitchConfirmations = 3,
    int LostAfterMisses = 3,
    double DelayAlpha = 0.3);

/// <summary>
/// Maps each live vehicle position to a GTFS trip and a position along that trip's shape. A light
/// map-matching scheme in the OneBusAway / Cathey–Dailey style: a deterministic score (schedule
/// fit plus penalties) chooses among the candidate trips of the route, and hysteresis keeps a
/// vehicle on its matched trip through GPS jitter — the match switches only when a challenger
/// clearly and repeatedly fits better, and the vehicle is dropped only when it falls off every
/// candidate for several observations in a row.
/// <para>
/// Pure: no EF, no IO. The caller supplies the day's <see cref="TransitNetwork"/> and the service
/// seconds of the observation. Per-vehicle state (last distance, held trip, miss counter,
/// challenger streak, delay EMA) is kept internally, keyed by vehicle id.
/// </para>
/// <para>
/// Each call is matched on the one network it is given. For a bus on a 24:xx trip after midnight
/// the caller passes the previous day's network and seconds past 86 400 (see ADR-007).
/// </para>
/// </summary>
public sealed class TripMatcher
{
    // Internal, not worth exposing as options.
    private const double BackWindowM = 150;      // how far behind the last distance a projection may land
    private const double ForwardWindowM = 2000;  // how far ahead to search from the last distance
    private const double BackwardMoveM = 100;    // progress regressing more than this is penalised
    private const double FinishedGraceSec = 120; // past the scheduled end, the trip is treated as finished
    private const double BackwardPenaltySec = 1800;
    private const double EvidenceSpeedKmh = 5;   // slower than this, the heading says nothing
    private const double TurnaroundM = 200;      // this close to its last stop a standing bus may take the return trip
    private const double OwnedPenaltySec = 1_000_000; // dominates: a trip already held by another vehicle is avoided

    private sealed class VehState
    {
        public string? TripId;
        public string? ShapeId;
        public double? LastDist;
        public int MissCount;
        public string? ChallengerTripId;
        public int ChallengerStreak;
        public double DelayEma;
        public bool DelaySet;
    }

    private readonly MatcherOptions _opt;
    private readonly Dictionary<string, VehState> _states = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _tripOwner = new(StringComparer.Ordinal); // trip id -> vehicle id

    public TripMatcher(MatcherOptions options) => _opt = options ?? throw new ArgumentNullException(nameof(options));

    /// <summary>Number of times a declared trip id was rejected because its geometry did not fit.</summary>
    public int DeclaredMismatches { get; private set; }

    /// <summary>Drops all state for a vehicle (e.g. when its feed goes quiet).</summary>
    public void Forget(string vehicleId)
    {
        if (_states.Remove(vehicleId, out var st) && st.TripId is not null)
            ReleaseOwner(st.TripId, vehicleId);
    }

    /// <summary>
    /// Matches one observation. Returns the match, or null when the vehicle cannot be placed on
    /// any candidate trip (no fit yet, or lost after repeated gate failures on its held trip).
    /// </summary>
    public TripMatch? Update(VehicleObservation obs, TransitNetwork net, int serviceSec)
    {
        ArgumentNullException.ThrowIfNull(obs);
        ArgumentNullException.ThrowIfNull(net);

        // Not a place on the map: no match, and the vehicle's state stays as it was.
        if (!double.IsFinite(obs.Position.Lat) || !double.IsFinite(obs.Position.Lon)) return null;

        var state = _states.TryGetValue(obs.VehicleId, out var existing) ? existing : _states[obs.VehicleId] = new VehState();
        var projCache = new Dictionary<string, ShapeProjection>(StringComparer.Ordinal);

        ShapeProjection ProjectTrip(ScheduledTrip trip)
        {
            var pattern = net.PatternOf(trip);
            var shape = net.ShapeOf(pattern);
            if (projCache.TryGetValue(shape.ShapeId, out var cached)) return cached;

            double from = 0, to = double.PositiveInfinity;
            if (state.LastDist is double ld && state.ShapeId == shape.ShapeId)
            {
                from = Math.Max(0, ld - BackWindowM);
                to = ld + ForwardWindowM;
            }
            var proj = shape.Project(obs.Position, from, to);
            projCache[shape.ShapeId] = proj;
            return proj;
        }

        bool Gate(ScheduledTrip trip, ShapeProjection proj)
        {
            if (proj.OffsetM > _opt.MaxOffsetM) return false;
            if (obs.HeadingDeg is double hdg && obs.SpeedKmh > EvidenceSpeedKmh)
            {
                var bearing = net.ShapeOf(net.PatternOf(trip)).BearingAt(proj.DistanceAlongM);
                if (Geodesy.AngleDiffDeg(hdg, bearing) > _opt.MaxHeadingDiffDeg) return false;
            }
            return true;
        }

        double ScoreOf(ScheduledTrip trip, ShapeProjection proj)
        {
            var pattern = net.PatternOf(trip);
            var sched = trip.ScheduledSecAt(pattern, proj.DistanceAlongM);
            var score = Math.Abs(serviceSec - sched);
            if (state.LastDist is double ld && state.ShapeId == net.ShapeOf(pattern).ShapeId
                && proj.DistanceAlongM < ld - BackwardMoveM)
                score += BackwardPenaltySec;
            if (_tripOwner.TryGetValue(trip.TripId, out var owner) && owner != obs.VehicleId)
                score += OwnedPenaltySec;
            return score;
        }

        // Best gated candidate among the route's active trips (optionally excluding one trip, or
        // looking in one direction only).
        (ScheduledTrip Trip, ShapeProjection Proj, double Score)? BestCandidate(string? excludeTripId, int? onlyDirection = null)
        {
            (ScheduledTrip, ShapeProjection, double)? best = null;

            void Scan(int? dir)
            {
                foreach (var trip in net.TripsFor(obs.RouteId, dir))
                {
                    if (excludeTripId is not null && trip.TripId == excludeTripId) continue;
                    if (serviceSec < trip.StartSec - _opt.EarlyWindowSec || serviceSec > trip.EndSec + _opt.LateWindowSec) continue;
                    var proj = ProjectTrip(trip);
                    if (!Gate(trip, proj)) continue;
                    var score = ScoreOf(trip, proj);
                    if (best is null || score < best.Value.Item3
                        || (score == best.Value.Item3 && string.CompareOrdinal(trip.TripId, best.Value.Item1.TripId) < 0))
                        best = (trip, proj, score);
                }
            }

            if (onlyDirection is not null)
            {
                Scan(onlyDirection);
                return best is null ? null : (best.Value.Item1, best.Value.Item2, best.Value.Item3);
            }
            Scan(obs.DirectionId);
            // If a direction was declared but nothing fits, or no direction was given, try both.
            if (best is null && obs.DirectionId is not null) Scan(null);
            return best is null ? null : (best.Value.Item1, best.Value.Item2, best.Value.Item3);
        }

        // 1. Declared trip (trusted only once its geometry fits).
        if (obs.DeclaredTripId is not null && net.Trips.TryGetValue(obs.DeclaredTripId, out var declared))
        {
            var dproj = ProjectTrip(declared);
            if (dproj.OffsetM <= _opt.MaxOffsetM)
            {
                ClearChallenger(state);
                state.MissCount = 0;
                return Commit(net, state, obs, declared, dproj, serviceSec, MatchMethod.Declared);
            }
            DeclaredMismatches++;
        }

        // A vehicle that changed line starts over.
        if (state.TripId is not null && net.Trips.TryGetValue(state.TripId, out var old) && old.RouteId != obs.RouteId)
        {
            ReleaseOwner(old.TripId, obs.VehicleId);
            Reset(state);
            projCache.Clear();
        }

        // 2-5. Held trip with hysteresis.
        if (state.TripId is not null && net.Trips.TryGetValue(state.TripId, out var held))
        {
            var pattern = net.PatternOf(held);
            var shape = net.ShapeOf(pattern);
            var hproj = ProjectTrip(held);
            var finished = hproj.DistanceAlongM >= pattern.StopDistM[^1] - 1.0
                           || serviceSec > held.EndSec + FinishedGraceSec
                           // Not due for hours: the same trip id on the next service day, not this run.
                           || serviceSec < held.StartSec - _opt.EarlyWindowSec;

            if (!finished)
            {
                if (!Gate(held, hproj))
                {
                    state.MissCount++;
                    if (state.MissCount >= _opt.LostAfterMisses)
                    {
                        ReleaseOwner(state.TripId!, obs.VehicleId);
                        Reset(state);
                        return null; // lost
                    }
                    // Transient miss: keep the held trip, report a best-effort position.
                    return Commit(net, state, obs, held, hproj, serviceSec, MatchMethod.Inferred, resetMiss: false);
                }

                state.MissCount = 0;
                var heldScore = ScoreOf(held, hproj);
                // Without a declared direction, a bus standing mid-route gives no evidence of having turned round.
                var standing = obs.DirectionId is null && (obs.HeadingDeg is null || obs.SpeedKmh <= EvidenceSpeedKmh);
                var atTurnaround = pattern.StopDistM[^1] - hproj.DistanceAlongM <= TurnaroundM;
                var challenger = BestCandidate(held.TripId, standing && !atTurnaround ? held.DirectionId : null);
                if (challenger is { } ch && heldScore - ch.Score >= _opt.SwitchMarginSec)
                {
                    if (state.ChallengerTripId == ch.Trip.TripId) state.ChallengerStreak++;
                    else { state.ChallengerTripId = ch.Trip.TripId; state.ChallengerStreak = 1; }

                    if (state.ChallengerStreak >= _opt.SwitchConfirmations)
                    {
                        ReleaseOwner(held.TripId, obs.VehicleId);
                        ClearChallenger(state);
                        return Commit(net, state, obs, ch.Trip, ch.Proj, serviceSec, MatchMethod.Inferred);
                    }
                    return Commit(net, state, obs, held, hproj, serviceSec, MatchMethod.Inferred);
                }

                ClearChallenger(state);
                return Commit(net, state, obs, held, hproj, serviceSec, MatchMethod.Inferred);
            }

            // Finished: give up the trip and let a fresh pick find the next one.
            ReleaseOwner(state.TripId!, obs.VehicleId);
            Reset(state);
        }

        // Fresh pick (new vehicle, or the held trip finished / was lost).
        var pick = BestCandidate(excludeTripId: null);
        if (pick is null)
        {
            state.MissCount++;
            return null;
        }
        state.MissCount = 0;
        return Commit(net, state, obs, pick.Value.Trip, pick.Value.Proj, serviceSec, MatchMethod.Inferred);
    }

    private TripMatch Commit(TransitNetwork net, VehState state, VehicleObservation obs, ScheduledTrip trip,
        ShapeProjection proj, int serviceSec, MatchMethod method, bool resetMiss = true)
    {
        var pattern = net.PatternOf(trip);
        var shape = net.ShapeOf(pattern);
        var distM = Math.Clamp(proj.DistanceAlongM, 0, shape.LengthM);

        // Delay vs the schedule; while waiting at the first stop it is clamped to >= 0.
        double rawDelay;
        if (distM <= pattern.StopDistM[0] + 1e-6)
            rawDelay = Math.Max(0, serviceSec - trip.DepSec[0]);
        else
            rawDelay = serviceSec - trip.ScheduledSecAt(pattern, distM);

        var sameTrip = state.TripId == trip.TripId;
        if (!sameTrip || !state.DelaySet)
        {
            state.DelayEma = rawDelay;
            state.DelaySet = true;
        }
        else
        {
            state.DelayEma = _opt.DelayAlpha * rawDelay + (1 - _opt.DelayAlpha) * state.DelayEma;
        }

        var nextIdx = 0;
        while (nextIdx < pattern.StopCount && pattern.StopDistM[nextIdx] < distM) nextIdx++;
        if (nextIdx >= pattern.StopCount) nextIdx = pattern.StopCount - 1;

        // Ownership: one vehicle per trip. Drop a trip this vehicle used to hold.
        if (state.TripId is not null && state.TripId != trip.TripId)
            ReleaseOwner(state.TripId, obs.VehicleId);
        _tripOwner[trip.TripId] = obs.VehicleId;

        state.TripId = trip.TripId;
        state.ShapeId = shape.ShapeId;
        state.LastDist = distM;
        if (resetMiss) state.MissCount = 0;

        return new TripMatch(obs.VehicleId, trip.TripId, trip.RouteId, trip.DirectionId, pattern.PatternId,
            distM, shape.LengthM, nextIdx, pattern.StopIds[nextIdx], state.DelayEma, proj.OffsetM, method, obs.UnixTime);
    }

    private void ReleaseOwner(string tripId, string vehicleId)
    {
        if (_tripOwner.TryGetValue(tripId, out var owner) && owner == vehicleId)
            _tripOwner.Remove(tripId);
    }

    private static void ClearChallenger(VehState state)
    {
        state.ChallengerTripId = null;
        state.ChallengerStreak = 0;
    }

    private static void Reset(VehState state)
    {
        state.TripId = null;
        state.ShapeId = null;
        state.LastDist = null;
        state.MissCount = 0;
        state.DelaySet = false;
        state.DelayEma = 0;
        ClearChallenger(state);
    }
}
