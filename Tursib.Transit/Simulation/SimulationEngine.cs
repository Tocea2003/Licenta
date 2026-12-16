using Tursib.Transit.Control;
using Tursib.Transit.Geometry;
using Tursib.Transit.Network;

namespace Tursib.Transit.Simulation;

/// <summary>
/// A deterministic, in-process simulation of scheduled bus trips, kept in the pure transit
/// library so the backend twin, the simulator and the stage-4 experiments all drive the same
/// dynamics. One vehicle runs each scheduled trip; between stops it moves along the GTFS shape
/// at the scheduled run time perturbed by a log-normal noise (capped at the free-flow speed),
/// and at each stop it dwells for a base time plus a term proportional to the passengers that
/// arrived since the previous bus left — the classic headway-dependent dwell, so a late bus
/// collects more passengers and falls further behind and bunching emerges on its own. No
/// holding is applied unless an <see cref="IHoldingPolicy"/> is supplied (stage 4); the default
/// is no control.
/// <para>
/// Every stochastic value is drawn from a stream keyed by (<see cref="SimulationOptions.Seed"/>,
/// trip id, stop index, kind) via <see cref="SimRandom"/>, so two runs with the same seed, or
/// two policies on the same seed, see identical draws (common random numbers).
/// </para>
/// </summary>
public sealed class SimulationEngine
{
    private enum Phase { Scheduled, Running, Dwelling, Holding, Finished }

    private sealed class Vehicle
    {
        public required ScheduledTrip Trip;
        public required TripPattern Pattern;
        public required ShapeGeometry Shape;
        public required double[] Dist;          // pattern.StopDistM
        public string? VehicleId;
        public Phase Phase = Phase.Scheduled;

        // Running: from stop Idx to Idx+1 over [PhaseStart, PhaseEnd].
        // Dwelling/Holding: at stop Idx over [PhaseStart, PhaseEnd] (PhaseEnd = departure).
        public int Idx;
        public double PhaseStart;
        public double PhaseEnd;

        // Dwell in progress, finalized into a StopEvent at departure (so ApplyHold can extend it).
        public double PendingArr;
        public int PendingBoardings;
        public double PendingHold;

        public int Load;
        public double HeadingDeg;
        public readonly List<TrajectorySample> Trajectory = [];
    }

    private readonly TransitNetwork _net;
    private readonly SimulationScenario _sc;
    private readonly SimulationOptions _opt;
    private readonly IHoldingPolicy _policy;
    private readonly IControlStopSelector? _controlStops;

    private readonly VehicleIdPool _idPool = new();
    private readonly List<Vehicle> _vehicles = [];
    private readonly Dictionary<(string TripId, int StopIndex), int> _delays = new();
    private readonly Dictionary<(int RouteId, int DirectionId, int StopId), double> _lastDeparture = new();
    private readonly Dictionary<(int RouteId, int DirectionId), double> _defaultHeadway = new();

    private readonly List<StopEvent> _stopEvents = [];
    private readonly List<HoldRecord> _holds = [];

    private double _simTime;          // time fully processed by the event loop
    private bool _recordTrajectories;

    public SimulationEngine(
        TransitNetwork net,
        SimulationScenario sc,
        SimulationOptions opt,
        IHoldingPolicy? policy = null,
        IControlStopSelector? controlStops = null)
    {
        _net = net ?? throw new ArgumentNullException(nameof(net));
        _sc = sc ?? throw new ArgumentNullException(nameof(sc));
        _opt = opt ?? throw new ArgumentNullException(nameof(opt));
        _policy = policy ?? NoControlPolicy.Instance;
        _controlStops = controlStops;

        NowSec = sc.StartSec;
        _simTime = sc.StartSec;

        foreach (var p in sc.Perturbations.OfType<DelayInjection>())
            _delays[(p.TripId, p.StopIndex)] = p.ExtraSec;

        BuildVehicles();
    }

    /// <summary>Current simulation time, seconds since the start of the service day.</summary>
    public double NowSec { get; private set; }

    /// <summary>Vehicles currently on the road (running, dwelling or holding).</summary>
    public IReadOnlyList<SimVehicleState> Vehicles { get; private set; } = [];

    /// <summary>Advances the clock by <paramref name="dtSec"/> and updates every vehicle.</summary>
    public void Step(double dtSec)
    {
        if (dtSec < 0) throw new ArgumentOutOfRangeException(nameof(dtSec));
        NowSec += dtSec;
        Advance(NowSec);
        UpdateKinematics(NowSec);
    }

    /// <summary>
    /// Runs the whole scenario from <see cref="SimulationScenario.StartSec"/> to
    /// <see cref="SimulationScenario.EndSec"/> at <see cref="SimulationOptions.TickSec"/>,
    /// sampling a trajectory point per active vehicle each tick, and returns the ground truth.
    /// </summary>
    public SimulationResult RunToEnd()
    {
        _recordTrajectories = true;
        var tick = _opt.TickSec > 0 ? _opt.TickSec : 1;
        // Sample the starting instant as well.
        UpdateKinematics(NowSec);
        SampleTrajectories();
        while (NowSec < _sc.EndSec - 1e-9)
        {
            var dt = Math.Min(tick, _sc.EndSec - NowSec);
            Step(dt);
            SampleTrajectories();
        }
        _recordTrajectories = false;

        var trajectories = _vehicles
            .Where(v => v.Trajectory.Count > 0)
            .ToDictionary(v => v.Trip.TripId, v => v.Trajectory.ToArray(), StringComparer.Ordinal);
        return new SimulationResult(_stopEvents.ToArray(), trajectories, _holds.ToArray());
    }

    /// <summary>
    /// Forces a hold on a vehicle currently dwelling at <paramref name="stopId"/>: extends its
    /// departure by <paramref name="holdSec"/>. Returns false when the vehicle is not dwelling
    /// at that stop (already departed, not there). Used to drive holds from outside the engine.
    /// </summary>
    public bool ApplyHold(string vehicleId, int stopId, int holdSec)
    {
        if (holdSec <= 0) return false;
        var v = _vehicles.FirstOrDefault(x =>
            x.VehicleId == vehicleId
            && x.Phase is Phase.Dwelling or Phase.Holding
            && x.Pattern.StopIds[x.Idx] == stopId
            && NowSec <= x.PhaseEnd);
        if (v is null) return false;

        v.PendingHold += holdSec;
        v.PhaseEnd += holdSec;
        v.Phase = Phase.Holding;
        _holds.Add(new HoldRecord(vehicleId, v.Trip.TripId, stopId, holdSec, NowSec));
        return true;
    }

    private void BuildVehicles()
    {
        var cancelled = _sc.Perturbations.OfType<CancelTrip>().Select(c => c.TripId).ToHashSet(StringComparer.Ordinal);
        var routeSet = _sc.RouteIds.ToHashSet();

        bool InScope(ScheduledTrip t) =>
            routeSet.Contains(t.RouteId)
            && (_sc.DirectionId is not int d || t.DirectionId == d)
            && t.StartSec >= _sc.StartSec && t.StartSec <= _sc.EndSec;

        var scheduled = _net.Trips.Values.Where(InScope).Where(t => !cancelled.Contains(t.TripId)).ToList();

        // Extra trips: a shifted copy of their template (the template itself still runs).
        var extra = new List<ScheduledTrip>();
        foreach (var e in _sc.Perturbations.OfType<ExtraTrip>())
        {
            if (!_net.Trips.TryGetValue(e.TemplateTripId, out var template)) continue;
            var arr = template.ArrSec.Select(s => s + e.ShiftSec).ToArray();
            var dep = template.DepSec.Select(s => s + e.ShiftSec).ToArray();
            var id = $"{template.TripId}+extra{e.ShiftSec}";
            var copy = new ScheduledTrip(id, template.RouteId, template.DirectionId, template.ServiceId, template.PatternId, arr, dep);
            if (routeSet.Contains(copy.RouteId)
                && (_sc.DirectionId is not int d || copy.DirectionId == d)
                && copy.StartSec >= _sc.StartSec && copy.StartSec <= _sc.EndSec)
                extra.Add(copy);
        }

        foreach (var t in scheduled.Concat(extra).OrderBy(t => t.StartSec).ThenBy(t => t.TripId, StringComparer.Ordinal))
        {
            var pattern = _net.PatternOf(t);
            var shape = _net.ShapeOf(pattern);
            _vehicles.Add(new Vehicle
            {
                Trip = t,
                Pattern = pattern,
                Shape = shape,
                Dist = pattern.StopDistM,
                Idx = 0,
                PhaseStart = t.StartSec,
                PhaseEnd = t.StartSec,
                HeadingDeg = shape.BearingAt(pattern.StopDistM[0]),
            });
        }

        // Default headway per route/direction (for the first bus of the day at a stop).
        foreach (var g in _vehicles.GroupBy(v => (v.Trip.RouteId, v.Trip.DirectionId)))
        {
            var starts = g.Select(v => (double)v.Trip.StartSec).OrderBy(s => s).ToList();
            double headway = 600;
            if (starts.Count > 1)
            {
                var gaps = new List<double>();
                for (var i = 1; i < starts.Count; i++) gaps.Add(starts[i] - starts[i - 1]);
                gaps.Sort();
                headway = gaps[gaps.Count / 2]; // median gap
            }
            _defaultHeadway[g.Key] = Math.Max(60, headway);
        }
    }

    /// <summary>Processes every pending phase transition whose time is at or before <paramref name="target"/>.</summary>
    private void Advance(double target)
    {
        while (true)
        {
            Vehicle? next = null;
            foreach (var v in _vehicles)
            {
                if (v.Phase == Phase.Finished) continue;
                if (v.PhaseEnd > target + 1e-9) continue;
                if (next is null
                    || v.PhaseEnd < next.PhaseEnd
                    || (v.PhaseEnd == next.PhaseEnd && string.CompareOrdinal(v.Trip.TripId, next.Trip.TripId) < 0))
                    next = v;
            }
            if (next is null) break;
            ProcessTransition(next);
        }
        _simTime = target;
    }

    private void ProcessTransition(Vehicle v)
    {
        switch (v.Phase)
        {
            case Phase.Scheduled:
                Dispatch(v);
                break;
            case Phase.Running:
                Arrive(v);
                break;
            case Phase.Dwelling:
            case Phase.Holding:
                Depart(v);
                break;
        }
    }

    /// <summary>The vehicle leaves its first stop at the scheduled departure time.</summary>
    private void Dispatch(Vehicle v)
    {
        var t = v.Trip;
        v.VehicleId = _idPool.Acquire(t.RouteId);
        var stopId0 = v.Pattern.StopIds[0];

        var h0 = Headway(t.RouteId, t.DirectionId, stopId0, t.DepSec[0]);
        var boardings = Boardings(v, 0, h0);
        v.Load = boardings;
        _stopEvents.Add(new StopEvent(v.VehicleId!, t.TripId, t.RouteId, t.DirectionId, 0, stopId0,
            t.DepSec[0], t.DepSec[0], boardings, 0));
        _lastDeparture[(t.RouteId, t.DirectionId, stopId0)] = t.DepSec[0];

        BeginRun(v, 0, t.DepSec[0]);
    }

    /// <summary>Starts the run from stop <paramref name="fromIdx"/> at <paramref name="departSec"/>.</summary>
    private void BeginRun(Vehicle v, int fromIdx, double departSec)
    {
        var p = v.Pattern;
        var segDist = v.Dist[fromIdx + 1] - v.Dist[fromIdx];
        var schedRun = v.Trip.ArrSec[fromIdx + 1] - v.Trip.DepSec[fromIdx];
        var freeFlow = _opt.MaxSpeedMps > 0 ? segDist / _opt.MaxSpeedMps : 0;
        var baseTime = Math.Max(schedRun, freeFlow);

        var rng = SimRandom.For(_opt.Seed, v.Trip.TripId, fromIdx, "travel");
        var noisy = baseTime * rng.NextLogNormalUnitMean(_opt.TravelTimeCv);
        // Never imply a speed above free flow (keeps reported km/h well under the validator cap).
        var travel = Math.Max(freeFlow, noisy);
        if (travel <= 0) travel = 1;

        v.Idx = fromIdx;
        v.Phase = Phase.Running;
        v.PhaseStart = departSec;
        v.PhaseEnd = departSec + travel;
    }

    /// <summary>The vehicle reaches the next stop.</summary>
    private void Arrive(Vehicle v)
    {
        var t = v.Trip;
        var arrIdx = v.Idx + 1;
        var arrSec = v.PhaseEnd;
        var stopId = v.Pattern.StopIds[arrIdx];
        var last = arrIdx == v.Pattern.StopCount - 1;

        if (last)
        {
            // Terminus: record arrival, everyone alights, trip finished.
            _stopEvents.Add(new StopEvent(v.VehicleId!, t.TripId, t.RouteId, t.DirectionId, arrIdx, stopId,
                arrSec, arrSec, 0, 0));
            _lastDeparture[(t.RouteId, t.DirectionId, stopId)] = arrSec;
            v.Idx = arrIdx;
            v.Load = 0;
            v.Phase = Phase.Finished;
            v.PhaseStart = arrSec;
            v.PhaseEnd = arrSec;
            if (v.VehicleId is not null) _idPool.Release(t.RouteId, v.VehicleId);
            return;
        }

        var h = Headway(t.RouteId, t.DirectionId, stopId, arrSec);
        var boardings = Boardings(v, arrIdx, h);
        var dwell = _opt.DwellBaseSec + _opt.BoardSecPerPax * boardings;
        if (_delays.TryGetValue((t.TripId, arrIdx), out var extra)) dwell += extra;

        var hold = 0.0;
        if (_controlStops is null || _controlStops.IsControlStop(t.RouteId, t.DirectionId, arrIdx, stopId))
        {
            hold = _policy.HoldSeconds(new HoldingContext(
                v.VehicleId!, t.TripId, t.RouteId, t.DirectionId, arrIdx, stopId, arrSec, h));
            if (hold < 0) hold = 0;
            if (hold > 0) _holds.Add(new HoldRecord(v.VehicleId!, t.TripId, stopId, hold, arrSec));
        }

        // Passengers board; a fraction of the load alights.
        var alightRng = SimRandom.For(_opt.Seed, t.TripId, arrIdx, "alight");
        var alightFraction = alightRng.NextDouble(0.2, 0.5);
        v.Load = Math.Max(0, (int)Math.Round((v.Load + boardings) * (1 - alightFraction)));

        v.Idx = arrIdx;
        v.Phase = hold > 0 ? Phase.Holding : Phase.Dwelling;
        v.PhaseStart = arrSec;
        v.PhaseEnd = arrSec + dwell + hold;
        v.PendingArr = arrSec;
        v.PendingBoardings = boardings;
        v.PendingHold = hold;
    }

    /// <summary>The vehicle leaves a mid-route stop after dwelling (and any hold).</summary>
    private void Depart(Vehicle v)
    {
        var t = v.Trip;
        var stopId = v.Pattern.StopIds[v.Idx];
        var depSec = v.PhaseEnd;

        _stopEvents.Add(new StopEvent(v.VehicleId!, t.TripId, t.RouteId, t.DirectionId, v.Idx, stopId,
            v.PendingArr, depSec, v.PendingBoardings, v.PendingHold));
        _lastDeparture[(t.RouteId, t.DirectionId, stopId)] = depSec;

        BeginRun(v, v.Idx, depSec);
    }

    private int Boardings(Vehicle v, int stopIndex, double headwaySec)
    {
        var lambda = _opt.PaxPerMinPerStop * _opt.DemandMultiplier / 60.0;
        var mean = Math.Max(0, lambda * headwaySec);
        var rng = SimRandom.For(_opt.Seed, v.Trip.TripId, stopIndex, "boardings");
        return rng.NextPoisson(mean);
    }

    private double Headway(int routeId, int directionId, int stopId, double nowSec)
    {
        if (_lastDeparture.TryGetValue((routeId, directionId, stopId), out var prev))
            return Math.Max(0, nowSec - prev);
        return _defaultHeadway.GetValueOrDefault((routeId, directionId), 600);
    }

    private void SampleTrajectories()
    {
        if (!_recordTrajectories) return;
        foreach (var v in _vehicles)
        {
            if (v.Phase is Phase.Scheduled or Phase.Finished) continue;
            v.Trajectory.Add(new TrajectorySample(NowSec, CurrentDist(v)));
        }
    }

    private double CurrentDist(Vehicle v)
    {
        if (v.Phase == Phase.Running)
        {
            var from = v.Dist[v.Idx];
            var to = v.Dist[v.Idx + 1];
            var span = v.PhaseEnd - v.PhaseStart;
            var f = span > 0 ? Math.Clamp((NowSec - v.PhaseStart) / span, 0, 1) : 1;
            return from + f * (to - from);
        }
        return v.Dist[v.Idx];
    }

    private void UpdateKinematics(double now)
    {
        var states = new List<SimVehicleState>(_vehicles.Count);
        foreach (var v in _vehicles)
        {
            if (v.Phase is Phase.Scheduled or Phase.Finished) continue;

            var dist = CurrentDist(v);
            var position = v.Shape.PointAt(dist);
            double speed;
            int nextStopIndex;
            string status;

            if (v.Phase == Phase.Running)
            {
                var segDist = v.Dist[v.Idx + 1] - v.Dist[v.Idx];
                var travel = v.PhaseEnd - v.PhaseStart;
                speed = travel > 0 ? segDist / travel : 0;
                v.HeadingDeg = v.Shape.BearingAt(dist);
                nextStopIndex = v.Idx + 1;
                status = "running";
            }
            else
            {
                speed = 0;
                nextStopIndex = v.Idx;
                status = v.Phase == Phase.Holding ? "holding" : "dwelling";
            }

            states.Add(new SimVehicleState(
                v.VehicleId!, v.Trip.TripId, v.Trip.RouteId, v.Trip.DirectionId,
                dist, position, speed, v.HeadingDeg, status, nextStopIndex, v.Load));
        }
        Vehicles = states;
    }
}
