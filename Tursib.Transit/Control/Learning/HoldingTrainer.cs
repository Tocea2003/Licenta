using Tursib.Transit.Experiments;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace Tursib.Transit.Control.Learning;

/// <summary>Settings of a training run.</summary>
/// <param name="TripTimeWeight">Cost of a second of mean trip time against a second of mean waiting (w).</param>
/// <param name="UseFollower">False hides the bus behind from the agent, leaving it what the classical policies see.</param>
/// <param name="Population">Policies tried per iteration.</param>
/// <param name="Elite">How many of the best ones the next iteration is drawn around.</param>
/// <param name="Episodes">Simulated windows per scenario on which every policy of an iteration is tried.</param>
/// <param name="FirstSeed">First simulation seed; keep it away from the evaluation seeds.</param>
public sealed record HoldingTrainingOptions(
    double TripTimeWeight = 0.1,
    bool UseFollower = true,
    double MaxHoldSec = 180,
    int Population = 48,
    int Elite = 8,
    int Iterations = 20,
    int Episodes = 40,
    int FirstSeed = 1_000_000);

/// <summary>
/// Reinforcement learning of a holding policy by direct policy search (the cross-entropy method,
/// Rubinstein 1999; Mannor et al. 2003). An episode is one simulated window; its cost is
/// <c>mean wait + w · mean trip time</c>, the objective the policies are compared on. Each iteration
/// draws policies from a normal distribution over the gains of <see cref="LearnedHoldingModel"/>, runs
/// all of them on the same new episodes (common random numbers) and moves the distribution to the best.
/// The learner sees only the cost of whole episodes: it has no model of how buses or passengers behave.
/// </summary>
public static class HoldingTrainer
{
    private const int Size = LearnedHoldingModel.StageCount * LearnedHoldingModel.GainCount;
    private const double InitialDeviation = 0.4;
    private const double Smoothing = 0.7;

    /// <param name="onIteration">Called with the centre of the distribution after every iteration (learning curve).</param>
    public static LearnedHoldingModel Train(
        TransitNetwork net, IReadOnlyList<SimulationScenario> scenarios, SimulationOptions sim,
        HoldingTrainingOptions opt, Action<int, LearnedHoldingModel>? onIteration = null)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(opt);
        if (scenarios is not { Count: > 0 }) throw new ArgumentException("At least one scenario is required.", nameof(scenarios));
        if (opt.Iterations < 1 || opt.Episodes < 1 || opt.Elite < 2 || opt.Population < opt.Elite)
            throw new ArgumentException("Iterations and episodes must be positive, and the population at least the elite (2 or more).", nameof(opt));

        var stops = new DefaultControlStopSelector(net);
        var mean = new double[Size];           // starts at "never hold"
        var deviation = Enumerable.Repeat(InitialDeviation, Size).ToArray();
        for (var iteration = 0; iteration < opt.Iterations; iteration++)
        {
            var rng = SimRandom.For(opt.FirstSeed, "cem", iteration, "gains");
            var candidates = new double[opt.Population][];
            for (var c = 0; c < candidates.Length; c++)
                candidates[c] = mean.Select((m, i) => m + deviation[i] * rng.NextNormal()).ToArray();
            var policies = candidates.Select(g => (IHoldingPolicy)new LearnedHoldingPolicy(Model(g, opt))).ToArray();

            // Every (scenario, seed) fills its own slot, so the order of the threads does not matter.
            var runs = new double[scenarios.Count * opt.Episodes][];
            var firstSeed = opt.FirstSeed + iteration * opt.Episodes;
            Parallel.For(0, runs.Length, k =>
                runs[k] = ExperimentRunner.Run(net, scenarios[k % scenarios.Count], sim with { Seed = firstSeed + k / scenarios.Count }, policies, 1, stops)
                    .Select(s => Cost(s.PerSeed[0], opt.TripTimeWeight)).ToArray());

            var elite = Enumerable.Range(0, candidates.Length).OrderBy(c => runs.Sum(r => r[c])).Take(opt.Elite).Select(c => candidates[c]).ToArray();
            for (var i = 0; i < Size; i++)
            {
                var m = elite.Average(e => e[i]);
                var d = Math.Sqrt(elite.Average(e => (e[i] - m) * (e[i] - m)));
                mean[i] = Smoothing * m + (1 - Smoothing) * mean[i];
                deviation[i] = Smoothing * d + (1 - Smoothing) * deviation[i];
            }
            onIteration?.Invoke(iteration + 1, Model(mean, opt));
        }
        return Model(mean, opt);
    }

    /// <summary>The objective: mean waiting time plus w times the mean trip time, seconds.</summary>
    public static double Cost(ExperimentMetrics m, double tripTimeWeight) => m.MeanWaitSec + tripTimeWeight * m.MeanTripTimeSec;

    private static LearnedHoldingModel Model(double[] gains, HoldingTrainingOptions opt) =>
        new(opt.TripTimeWeight, opt.UseFollower, opt.MaxHoldSec, gains.Chunk(LearnedHoldingModel.GainCount).ToArray());
}
