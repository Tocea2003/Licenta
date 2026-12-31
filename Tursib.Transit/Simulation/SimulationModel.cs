using Tursib.Transit.Geometry;

namespace Tursib.Transit.Simulation;

/// <summary>
/// Tuning of the simulation. Defaults match the stage-3B write-up; override <see cref="Seed"/>
/// for a different run of the same scenario (the draws stay reproducible per seed).
/// </summary>
/// <param name="Seed">Run seed; every stochastic draw is keyed by it (common random numbers).</param>
/// <param name="TickSec">Step used by <see cref="SimulationEngine.RunToEnd"/> (trajectory sampling).</param>
/// <param name="TravelTimeCv">Coefficient of variation of the per-segment travel-time noise.</param>
/// <param name="PaxPerMinPerStop">Base passenger arrival rate at a stop, people per minute.</param>
/// <param name="DemandMultiplier">Scales the arrival rate (e.g. peak vs off-peak).</param>
/// <param name="DwellBaseSec">Fixed part of a stop dwell (doors, etc.).</param>
/// <param name="BoardSecPerPax">Seconds of dwell added per boarding passenger.</param>
/// <param name="MaxSpeedMps">Free-flow speed cap; travel time never implies a faster speed.</param>
/// <param name="TerminalDelayMedianSec">Median of the random (log-normal) delay with which a bus leaves its first stop; 0 turns it off.</param>
/// <param name="TerminalDelaySigma">Sigma of that delay's logarithm: how long its tail is.</param>
/// <param name="TerminalDelayMaxSec">Longest random delay at the first stop.</param>
public sealed record SimulationOptions(
    int Seed = 1,
    double TickSec = 1,
    double TravelTimeCv = 0.15,
    double PaxPerMinPerStop = 1.0,
    double DemandMultiplier = 1.0,
    double DwellBaseSec = 6,
    double BoardSecPerPax = 2.5,
    double MaxSpeedMps = 14,
    double TerminalDelayMedianSec = 0,
    double TerminalDelaySigma = 0,
    double TerminalDelayMaxSec = 900)
{
    /// <summary>
    /// Fitted to one recorded evening of real positions, late departures included (calibration A of
    /// docs/experiments/stage4-holding-calibrated.md).
    /// </summary>
    public static readonly SimulationOptions Calibrated = new(TravelTimeCv: 0.2, PaxPerMinPerStop: 0.35, DwellBaseSec: 3,
        TerminalDelayMedianSec: 34, TerminalDelaySigma: 1.84);
}

/// <summary>A deliberate disturbance injected into a scenario (base type).</summary>
public abstract record Perturbation;

/// <summary>Adds <paramref name="ExtraSec"/> to the dwell of one trip at one stop (a late dispatch, a long boarding).</summary>
public sealed record DelayInjection(string TripId, int StopIndex, int ExtraSec) : Perturbation;

/// <summary>Removes a scheduled trip (no vehicle runs it).</summary>
public sealed record CancelTrip(string TripId) : Perturbation;

/// <summary>Runs an extra vehicle on the pattern of <paramref name="TemplateTripId"/>, shifted by <paramref name="ShiftSec"/>.</summary>
public sealed record ExtraTrip(string TemplateTripId, int ShiftSec) : Perturbation;

/// <summary>
/// What to simulate: which routes (and optionally one direction), the service-day window in
/// seconds, and the disturbances to apply. A trip is driven by a vehicle when it starts within
/// [<paramref name="StartSec"/>, <paramref name="EndSec"/>]. <paramref name="HorizonSec"/>
/// (default: <paramref name="EndSec"/>) is how far <see cref="SimulationEngine.RunToEnd"/> runs
/// the clock; experiments set it later than <c>EndSec</c> so the trips that start in the window
/// can finish.
/// </summary>
public sealed record SimulationScenario(
    IReadOnlyList<int> RouteIds,
    int? DirectionId,
    int StartSec,
    int EndSec,
    IReadOnlyList<Perturbation> Perturbations,
    int? HorizonSec = null);

/// <summary>
/// The live state of one vehicle. <paramref name="Status"/> is one of
/// scheduled, running, dwelling, holding, finished.
/// </summary>
public sealed record SimVehicleState(
    string VehicleId,
    string TripId,
    int RouteId,
    int DirectionId,
    double DistM,
    GeoPoint Position,
    double SpeedMps,
    double HeadingDeg,
    string Status,
    int NextStopIndex,
    int Load);

/// <summary>A vehicle visiting a stop: when it arrived and departed, how many boarded, how long it was held.</summary>
public sealed record StopEvent(
    string VehicleId,
    string TripId,
    int RouteId,
    int DirectionId,
    int StopIndex,
    int StopId,
    double ArrSec,
    double DepSec,
    int Boardings,
    double HoldSec);

/// <summary>A hold that was applied to a vehicle (empty under no-control).</summary>
public sealed record HoldRecord(string VehicleId, string TripId, int StopId, double HoldSec, double AtSec);

/// <summary>What happened to a hold asked for from outside the engine (stage 4C).</summary>
public enum ExternalHoldStatus
{
    /// <summary>The vehicle is at the stop and its departure was pushed back.</summary>
    Applied,

    /// <summary>The stop is ahead; the hold is added on arrival.</summary>
    Pending,

    /// <summary>No vehicle with that id is on the road (or the hold is not positive).</summary>
    UnknownVehicle,

    /// <summary>The vehicle already left the stop, or its trip does not hold there.</summary>
    StopNotAhead
}

/// <summary>The engine's answer to <see cref="SimulationEngine.RequestHold"/>.</summary>
public readonly record struct ExternalHoldTicket(ExternalHoldStatus Status, string? TripId, int StopIndex);

/// <summary>An external hold that was added to a vehicle's departure.</summary>
public sealed record ExternalHold(string VehicleId, string TripId, int StopIndex, int StopId, int HoldSec, double AtSec);

/// <summary>A single trajectory sample: time (service-day seconds) and distance along the pattern shape.</summary>
public readonly record struct TrajectorySample(double TSec, double DistM);

/// <summary>
/// The ground truth of a finished run: every stop event, a trajectory per trip (keyed by trip
/// id, since pooled vehicle ids are reused across trips), and every hold applied.
/// </summary>
public sealed record SimulationResult(
    IReadOnlyList<StopEvent> StopEvents,
    IReadOnlyDictionary<string, TrajectorySample[]> Trajectories,
    IReadOnlyList<HoldRecord> Holds);
