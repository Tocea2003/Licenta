using Tursib.Transit.Experiments;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Control.Learning;

/// <summary>Settings of a training run.</summary>
/// <param name="TripTimeWeight">Cost of one second of holding against one second of average waiting (w).</param>
/// <param name="UseFollower">False hides the bus behind from the agent, leaving it what the classical policies see.</param>
/// <param name="EpisodesPerRound">Simulated windows per scenario and round.</param>
/// <param name="Rounds">Rounds of collecting experience and refitting; the first one holds at random.</param>
/// <param name="Exploration">Share of random holds after the first round.</param>
/// <param name="FirstSeed">First simulation seed; keep it away from the evaluation seeds.</param>
public sealed record HoldingTrainingOptions(
    double TripTimeWeight = 0.1,
    bool UseFollower = true,
    double MaxHoldSec = 180,
    double StepSec = 10,
    int EpisodesPerRound = 200,
    int Rounds = 6,
    double Exploration = 0.3,
    int FirstSeed = 1_000_000);

/// <summary>
/// Batch reinforcement learning of a holding policy (fitted Q-iteration, Ernst et al. 2005): run the
/// simulator with an exploring policy, store every decision with its cost, and regress
/// <c>Q(s, a) = cost + min Q(s', a')</c> over all experience so far, from the last control stop back
/// to the first. Every bus is an agent and all share one Q-function.
/// <para>
/// The cost of a decision covers the stops until the bus's next decision: for each,
/// <c>(h1² + h2²) / (H1 + H2)</c>, where h1 and h2 are the gaps ahead of and behind the bus and H1
/// and H2 the scheduled ones, divided by the stops of the trip, minus the same in a run without
/// control on the same random draws (a constant for the agent that removes most of the noise); plus <c>w</c> times the hold. That is the bus's own effect on "mean wait + w · mean trip time",
/// the objective the policies are compared on. It is stored divided by H.
/// </para>
/// </summary>
public static class HoldingTrainer
{
    private readonly record struct Decision(string TripId, int StopIndex, HoldingState State, double HoldSec);

    private readonly record struct Transition(HoldingState State, double HoldRatio, double Cost, HoldingState? Next);

    /// <summary>Acts greedily or at random and writes down every decision.</summary>
    private sealed class ExploringPolicy(HoldingQModel? model, HoldingTrainingOptions opt, int seed) : IHoldingPolicy
    {
        public List<Decision> Log { get; } = [];

        public double HoldSeconds(HoldingContext ctx)
        {
            if (HoldingState.From(ctx, opt.UseFollower) is not { } s) return 0;
            var rng = SimRandom.For(seed, ctx.TripId, ctx.StopIndex, "explore");
            double hold;
            if (model is null || rng.NextDouble() < opt.Exploration)
                hold = Math.Floor(rng.NextDouble() * (Math.Floor(opt.MaxHoldSec / opt.StepSec) + 1)) * opt.StepSec;
            else
                hold = model.Best(s).HoldSec;
            Log.Add(new Decision(ctx.TripId, ctx.StopIndex, s, hold));
            return hold;
        }
    }

    /// <param name="onRound">Called with the model after every round (learning curve).</param>
    public static HoldingQModel Train(
        TransitNetwork net, IReadOnlyList<SimulationScenario> scenarios, SimulationOptions sim,
        HoldingTrainingOptions opt, Action<int, HoldingQModel>? onRound = null)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(opt);
        if (scenarios is not { Count: > 0 }) throw new ArgumentException("At least one scenario is required.", nameof(scenarios));
        if (opt.Rounds < 1 || opt.EpisodesPerRound < 1 || !(opt.StepSec > 0) || !(opt.MaxHoldSec >= opt.StepSec))
            throw new ArgumentException("Rounds, episodes, step and maximum hold must be positive.", nameof(opt));

        var stops = new DefaultControlStopSelector(net);
        var cases = scenarios.Select(sc => (
            Scenario: sc with { HorizonSec = sc.HorizonSec ?? sc.EndSec + ExperimentRunner.FinishMarginSec },
            Schedule: ScheduleReference.From(net, sc))).ToArray();

        var experience = new List<Transition>();
        HoldingQModel? model = null;
        for (var round = 0; round < opt.Rounds; round++)
        {
            var current = model;
            var episodes = new List<Transition>[cases.Length * opt.EpisodesPerRound];
            // Each episode depends only on its own seed and slot, so the order of the threads does not matter.
            Parallel.For(0, episodes.Length, i =>
            {
                var (scenario, schedule) = cases[i % cases.Length];
                var seed = opt.FirstSeed + round * episodes.Length + i;
                var policy = new ExploringPolicy(current, opt, seed);
                var result = new SimulationEngine(net, scenario, sim with { Seed = seed }, policy, stops).RunToEnd(recordTrajectories: false);
                var uncontrolled = new SimulationEngine(net, scenario, sim with { Seed = seed }).RunToEnd(recordTrajectories: false);
                episodes[i] = Transitions(result.StopEvents, uncontrolled.StopEvents, policy.Log, schedule, opt.TripTimeWeight);
            });
            foreach (var e in episodes) experience.AddRange(e);
            model = Fit(experience, opt);
            onRound?.Invoke(round + 1, model);
        }
        return model!;
    }

    private static List<Transition> Transitions(
        IReadOnlyList<StopEvent> events, IReadOnlyList<StopEvent> uncontrolled, List<Decision> decisions,
        ScheduleReference schedule, double tripTimeWeight)
    {
        var extraWait = WaitAroundDepartures(events, schedule);
        var without = WaitAroundDepartures(uncontrolled, schedule);
        var lastStop = events.GroupBy(e => e.TripId).ToDictionary(g => g.Key, g => g.Max(e => e.StopIndex));

        var result = new List<Transition>(decisions.Count);
        foreach (var trip in decisions.GroupBy(d => d.TripId))
        {
            var own = trip.OrderBy(d => d.StopIndex).ToList();
            var last = lastStop.GetValueOrDefault(trip.Key);
            for (var i = 0; i < own.Count; i++)
            {
                var end = i + 1 < own.Count ? own[i + 1].StopIndex : last;   // the last stop has no departure
                double wait = 0;
                var complete = end > own[i].StopIndex;
                for (var j = own[i].StopIndex; j < end && complete; j++)
                    if (extraWait.TryGetValue((trip.Key, j), out var w) && without.TryGetValue((trip.Key, j), out var w0)) wait += w - w0;
                    else complete = false;
                if (!complete) continue;
                Decision? next = i + 1 < own.Count ? own[i + 1] : null;
                result.Add(new Transition(own[i].State, own[i].HoldSec / own[i].State.HeadwaySec,
                    (wait / last + tripTimeWeight * own[i].HoldSec) / own[i].State.HeadwaySec, next?.State));
            }
        }
        return result;
    }

    /// <summary>Waiting around each departure against the timetable; missing where a bus has no neighbour on one side.</summary>
    private static Dictionary<(string TripId, int StopIndex), double> WaitAroundDepartures(
        IReadOnlyList<StopEvent> events, ScheduleReference schedule)
    {
        var extraWait = new Dictionary<(string TripId, int StopIndex), double>();
        foreach (var g in events.GroupBy(e => (e.RouteId, e.DirectionId, e.StopId)))
        {
            var d = g.OrderBy(e => e.DepSec).ThenBy(e => e.TripId, StringComparer.Ordinal).ToList();
            var s = g.Select(e => schedule.ScheduledDepSec(e.TripId, e.StopIndex) ?? double.NaN).Order().ToList();
            for (var i = 1; i + 1 < d.Count; i++)
            {
                double h1 = d[i].DepSec - d[i - 1].DepSec, h2 = d[i + 1].DepSec - d[i].DepSec;
                double s1 = s[i] - s[i - 1], s2 = s[i + 1] - s[i];
                if (s1 + s2 > 0) extraWait[(d[i].TripId, d[i].StopIndex)] = (h1 * h1 + h2 * h2 - s1 * s1 - s2 * s2) / (s1 + s2);
            }
        }
        return extraWait;
    }

    /// <summary>One backward sweep: a trip decides at most once per stage, so the last stage needs no bootstrap.</summary>
    private static HoldingQModel Fit(List<Transition> experience, HoldingTrainingOptions opt)
    {
        const int n = HoldingQModel.FeatureCount;
        var weights = Enumerable.Range(0, HoldingQModel.StageCount).Select(_ => new double[n]).ToArray();
        var model = new HoldingQModel(opt.TripTimeWeight, opt.UseFollower, opt.MaxHoldSec, opt.StepSec, weights);
        Span<double> x = stackalloc double[n];
        for (var stage = HoldingQModel.StageCount - 1; stage >= 0; stage--)
        {
            var a = new double[n, n];
            var y = new double[n];
            foreach (var t in experience)
            {
                if (t.State.Stage != stage) continue;
                var target = t.Cost;
                if (t.Next is { } next && next.Stage > stage) target += model.Best(next).Cost * next.HeadwaySec / t.State.HeadwaySec;
                HoldingQModel.Features(t.State, t.HoldRatio, x);
                for (var i = 0; i < n; i++)
                {
                    y[i] += x[i] * target;
                    for (var j = 0; j <= i; j++) a[i, j] += x[i] * x[j];
                }
            }
            weights[stage] = SolveRidge(a, y, 1e-3);
        }
        return model;
    }

    /// <summary>Solves (A + ridge·I) w = y by Cholesky; only the lower triangle of A is read.</summary>
    private static double[] SolveRidge(double[,] a, double[] y, double ridge)
    {
        var n = y.Length;
        var l = new double[n, n];
        for (var i = 0; i < n; i++)
            for (var j = 0; j <= i; j++)
            {
                var sum = a[i, j] + (i == j ? ridge : 0);
                for (var k = 0; k < j; k++) sum -= l[i, k] * l[j, k];
                l[i, j] = i == j ? Math.Sqrt(Math.Max(sum, 1e-12)) : sum / l[j, j];
            }
        var w = new double[n];
        for (var i = 0; i < n; i++)
        {
            w[i] = y[i];
            for (var k = 0; k < i; k++) w[i] -= l[i, k] * w[k];
            w[i] /= l[i, i];
        }
        for (var i = n - 1; i >= 0; i--)
        {
            for (var k = i + 1; k < n; k++) w[i] -= l[k, i] * w[k];
            w[i] /= l[i, i];
        }
        return w;
    }
}
