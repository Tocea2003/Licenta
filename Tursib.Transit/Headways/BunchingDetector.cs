namespace Tursib.Transit.Headways;

/// <summary>
/// Turns headway samples into bunching episodes, with hysteresis so a single bad reading neither
/// opens nor closes one. One vehicle pair (unordered, per route/direction) is at most one open
/// episode at a time. Stateful and not thread-safe; keep it behind a single writer.
/// </summary>
public sealed class BunchingDetector
{
    /// <summary>Trips scheduled closer than this are a doubled departure, as in the experiments' metrics.</summary>
    private const double DoubledDepartureSec = 60;

    private readonly BunchingOptions _opt;
    private readonly Dictionary<PairKey, PairState> _pairs = new();

    public BunchingDetector(BunchingOptions options) => _opt = options ?? throw new ArgumentNullException(nameof(options));

    private readonly record struct PairKey(int RouteId, int DirectionId, string A, string B);

    private sealed class PairState
    {
        public int OpenStreak;
        public int CloseStreak;
        public long FirstBadAt;
        public double MinRatio = double.PositiveInfinity;
        public double MinDistanceM = double.PositiveInfinity;
        public BunchingSeverity MaxSeverity;
        public BunchingEpisode? Open;

        public void ResetPending()
        {
            OpenStreak = 0;
            MinRatio = double.PositiveInfinity;
            MinDistanceM = double.PositiveInfinity;
            MaxSeverity = BunchingSeverity.None;
        }

        public void Track(HeadwaySample s, BunchingSeverity sev)
        {
            if (s.Ratio is double r) MinRatio = Math.Min(MinRatio, r);
            MinDistanceM = Math.Min(MinDistanceM, s.DistanceHeadwayM);
            if (sev > MaxSeverity) MaxSeverity = sev;
        }
    }

    /// <summary>Number of vehicle pairs with an open episode.</summary>
    public int OpenCount => _pairs.Values.Count(p => p.Open is not null);

    /// <summary>
    /// Severity of one sample: Bunched when the ratio is under <see cref="BunchingOptions.BunchedRatio"/>
    /// or the vehicles are closer than <see cref="BunchingOptions.AbsoluteDistanceM"/>; Warning when
    /// the ratio is under <see cref="BunchingOptions.WarningRatio"/>; otherwise None. Two trips the
    /// timetable runs together (a doubled departure, within the same minute) are never bunched.
    /// </summary>
    public static BunchingSeverity Classify(HeadwaySample sample, BunchingOptions options)
    {
        ArgumentNullException.ThrowIfNull(sample);
        ArgumentNullException.ThrowIfNull(options);
        if (Math.Abs(sample.ScheduledHeadwaySec) < DoubledDepartureSec) return BunchingSeverity.None;
        if (sample.DistanceHeadwayM < options.AbsoluteDistanceM) return BunchingSeverity.Bunched;
        if (sample.Ratio is double r)
        {
            if (r < options.BunchedRatio) return BunchingSeverity.Bunched;
            if (r < options.WarningRatio) return BunchingSeverity.Warning;
        }
        return BunchingSeverity.None;
    }

    /// <summary>
    /// Feeds one evaluation (all current samples). Returns the episodes opened or closed by it:
    /// an opened episode has <c>EndedAt == null</c>, a closed one carries the final minima/maximum.
    /// A pair that no longer appears (a vehicle left, or the order changed) counts as recovered.
    /// </summary>
    public IReadOnlyList<BunchingEpisode> Evaluate(IReadOnlyList<HeadwaySample> samples, long now)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var changes = new List<BunchingEpisode>();
        var seen = new HashSet<PairKey>();

        foreach (var s in samples)
        {
            var key = KeyOf(s);
            if (!seen.Add(key)) continue; // defensive: one sample per pair per evaluation
            if (!_pairs.TryGetValue(key, out var st)) _pairs[key] = st = new PairState();
            var sev = Classify(s, _opt);

            if (st.Open is null)
            {
                if (sev == BunchingSeverity.None)
                {
                    st.ResetPending();
                    continue;
                }
                if (st.OpenStreak == 0) st.FirstBadAt = now;
                st.OpenStreak++;
                st.Track(s, sev);
                if (st.OpenStreak >= _opt.OpenAfter)
                {
                    st.CloseStreak = 0;
                    st.Open = Snapshot(Guid.NewGuid(), s, st, st.FirstBadAt, endedAt: null);
                    changes.Add(st.Open);
                }
            }
            else
            {
                st.Track(s, sev);
                var recovered = s.Ratio is double r
                    ? r > _opt.CloseRatio && s.DistanceHeadwayM >= _opt.AbsoluteDistanceM
                    : s.DistanceHeadwayM >= _opt.AbsoluteDistanceM;
                st.CloseStreak = recovered ? st.CloseStreak + 1 : 0;
                if (st.CloseStreak >= _opt.CloseAfter)
                    Close(key, st, now, changes);
                else
                    st.Open = Snapshot(st.Open.Id, null, st, st.Open.StartedAt, endedAt: null, template: st.Open);
            }
        }

        foreach (var key in _pairs.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            var st = _pairs[key];
            if (st.Open is null)
            {
                _pairs.Remove(key);
                continue;
            }
            st.CloseStreak++;
            if (st.CloseStreak >= _opt.CloseAfter)
                Close(key, st, now, changes);
        }
        return changes;
    }

    /// <summary>
    /// Closes every open episode at <paramref name="now"/> (graceful shutdown: the detector is about
    /// to be forgotten, so rows must not be left open). Returns the closed episodes and clears all state.
    /// </summary>
    public IReadOnlyList<BunchingEpisode> CloseAll(long now)
    {
        var closed = new List<BunchingEpisode>();
        foreach (var st in _pairs.Values)
        {
            if (st.Open is not null)
                closed.Add(Snapshot(st.Open.Id, null, st, st.Open.StartedAt, endedAt: Math.Max(now, st.Open.StartedAt), template: st.Open));
        }
        _pairs.Clear();
        return closed;
    }

    private void Close(PairKey key, PairState st, long now, List<BunchingEpisode> changes)
    {
        changes.Add(Snapshot(st.Open!.Id, null, st, st.Open.StartedAt, endedAt: now, template: st.Open));
        _pairs.Remove(key);
    }

    private static BunchingEpisode Snapshot(Guid id, HeadwaySample? s, PairState st, long startedAt, long? endedAt, BunchingEpisode? template = null)
    {
        var ratio = double.IsPositiveInfinity(st.MinRatio) ? 1.0 : st.MinRatio;
        return new BunchingEpisode(
            id,
            template?.RouteId ?? s!.RouteId,
            template?.DirectionId ?? s!.DirectionId,
            template?.LeaderVehicleId ?? s!.LeaderVehicleId,
            template?.FollowerVehicleId ?? s!.FollowerVehicleId,
            startedAt, endedAt, ratio, st.MinDistanceM, st.MaxSeverity);
    }

    private static PairKey KeyOf(HeadwaySample s) =>
        string.CompareOrdinal(s.LeaderVehicleId, s.FollowerVehicleId) <= 0
            ? new PairKey(s.RouteId, s.DirectionId, s.LeaderVehicleId, s.FollowerVehicleId)
            : new PairKey(s.RouteId, s.DirectionId, s.FollowerVehicleId, s.LeaderVehicleId);
}
