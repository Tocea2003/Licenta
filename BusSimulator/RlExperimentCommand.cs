using System.Globalization;
using System.Text;
using Tursib.Transit.Control;
using Tursib.Transit.Control.Learning;
using Tursib.Transit.Experiments;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace BusSimulator
{
    /// <summary>
    /// <c>rl-experiment</c>: trains the holding agent and compares it with tuned classical policies.
    /// Three disjoint seed sets: training, validation (where the classical parameters and the iteration of the agent are chosen) and
    /// test (the only one reported). Learning and tuning use lines 1 and 2 in the morning; the other
    /// scenarios show whether the result carries over.
    /// </summary>
    static class RlExperimentCommand
    {
        private const string Usage = "Usage: rl-experiment --network <file.json> --out <folder> [--test-seeds 200] [--iterations 20]";
        private const int ValidationSeed = 500_000, TestSeed = 10_001, ValidationSeeds = 100;
        private static readonly double[] TripTimeWeights = [0.05, 0.1, 0.2, 0.3];

        private sealed record Case(string Name, SimulationScenario Scenario, bool Trained);

        private static readonly Case[] Cases =
        [
            new("L1", Window(1, 0, 6, 9), true),
            new("L2", Window(2, 0, 6, 9), true),
            new("L5", Window(5, 1, 6, 9), false),
            new("L11", Window(11, 0, 6, 9), false),
            new("L1-pranz", Window(1, 0, 10, 13), false),
        ];

        /// <summary>Worlds the agent is tested in; it is trained only in the first.</summary>
        private static readonly (string Name, SimulationOptions Model)[] Worlds =
        [
            ("calibrat", SimulationOptions.Calibrated),
            ("cerere x3", SimulationOptions.Calibrated with { DemandMultiplier = 3 }),
            ("intarzieri moderate", SimulationOptions.Calibrated with { TerminalDelaySigma = 1.0 }),
            ("zgomot 0.5", SimulationOptions.Calibrated with { TravelTimeCv = 0.5 }),
        ];

        /// <summary>A policy that never holds at the first stop of a line.</summary>
        private sealed class MidRouteOnly(IHoldingPolicy inner) : IHoldingPolicy
        {
            public string Name => inner.Name.Replace("(", "-mid(", StringComparison.Ordinal);

            public double HoldSeconds(HoldingContext ctx) => ctx.StopIndex == 0 ? 0 : inner.HoldSeconds(ctx);
        }

        private static SimulationScenario Window(int route, int dir, int fromHour, int toHour) =>
            new([route], dir, fromHour * 3600, toHour * 3600, []);

        public static async Task<int> RunAsync(string[] args)
        {
            string? network = null, outDir = null;
            int testSeeds = 200, iterations = 20;
            for (var i = 0; i + 1 < args.Length; i += 2)
                switch (args[i])
                {
                    case "--network": network = args[i + 1]; break;
                    case "--out": outDir = args[i + 1]; break;
                    case "--test-seeds": testSeeds = int.Parse(args[i + 1], CultureInfo.InvariantCulture); break;
                    case "--iterations": iterations = int.Parse(args[i + 1], CultureInfo.InvariantCulture); break;
                    default: Console.Error.WriteLine($"error: unknown option '{args[i]}'\n{Usage}"); return 2;
                }
            if (network is null || outDir is null || args.Length % 2 != 0) { Console.Error.WriteLine(Usage); return 2; }

            var net = await ExperimentCommand.ReadNetworkFileAsync(network);
            Directory.CreateDirectory(outDir);

            var trainCases = Cases.Where(c => c.Trained).ToArray();
            var curve = new StringBuilder("w,policy,iteration,validation_cost\n");
            var csv = new StringBuilder("w,world,scenario,seen,policy,wait_s,d_wait_s,ci_wait_s,cv,d_cv,ci_cv,deviation,d_deviation,ci_deviation,"
                                        + "episodes,d_episodes,ci_episodes,d_trip_s,ci_trip_s,d_cost,ci_cost,rl_minus_cost,rl_minus_ci\n");

            // The classical candidates, once per training scenario on the validation seeds.
            var threshold = (from a in new[] { 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0 } from m in new[] { 60, 120, 180 }
                             select (IHoldingPolicy)new ThresholdHoldingPolicy(a, m)).ToArray();
            var daganzo = (from s in new[] { 0, 30, 60 } from a in new[] { 0.2, 0.4, 0.6, 0.8 } from m in new[] { 60, 120, 180 }
                           select (IHoldingPolicy)new DaganzoHoldingPolicy(s, a, m)).ToArray();
            // The same rules without holding at the first stop: does the agent win only by leaving that out?
            var midThreshold = threshold.Select(p => (IHoldingPolicy)new MidRouteOnly(p)).ToArray();
            var midDaganzo = daganzo.Select(p => (IHoldingPolicy)new MidRouteOnly(p)).ToArray();
            IHoldingPolicy[][] families = [threshold, daganzo, midThreshold, midDaganzo];
            var grid = families.SelectMany(f => f).Append(NoControlPolicy.Instance).ToArray();
            var gridRuns = trainCases.Select(c => Evaluate(net, c.Scenario, SimulationOptions.Calibrated, grid, ValidationSeed, ValidationSeeds)).ToArray();

            foreach (var w in TripTimeWeights)
            {
                double GridCost(int p) => gridRuns.Average(r => r[p].Average(m => HoldingTrainer.Cost(m, w)));
                double NamedCost(IHoldingPolicy p) => GridCost(Array.IndexOf(grid, p));
                var policies = new List<IHoldingPolicy> { NoControlPolicy.Instance };
                policies.AddRange(families.Select(f => f.MinBy(NamedCost)!));
                foreach (var (name, p) in new[] { "no-control", "threshold", "daganzo", "threshold-mid", "daganzo-mid" }.Zip(policies))
                    curve.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{w},{name},0,{NamedCost(p):0.###}"));

                foreach (var follower in new[] { false, true })
                {
                    // The iteration is chosen on the validation seeds, exactly as the classical parameters are.
                    LearnedHoldingModel? model = null;
                    var bestCost = double.PositiveInfinity;
                    HoldingTrainer.Train(net, trainCases.Select(c => c.Scenario).ToArray(), SimulationOptions.Calibrated,
                        new HoldingTrainingOptions(w, follower, Iterations: iterations), (iteration, m) =>
                        {
                            var cost = trainCases.Average(c => Evaluate(net, c.Scenario, SimulationOptions.Calibrated, [new LearnedHoldingPolicy(m)], ValidationSeed, ValidationSeeds)[0].Average(x => HoldingTrainer.Cost(x, w)));
                            curve.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{w},{(follower ? "rl" : "rl-forward")},{iteration},{cost:0.###}"));
                            if (cost < bestCost) (bestCost, model) = (cost, m);
                        });
                    policies.Add(new LearnedHoldingPolicy(model!));
                                        await File.WriteAllTextAsync(Path.Combine(outDir, string.Create(CultureInfo.InvariantCulture, $"rl-w{w}{(follower ? "" : "-forward")}.json")), model!.ToJson());
                }
                Console.Error.WriteLine(FormattableString.Invariant($"w={w}: {string.Join(" | ", policies.Skip(1).Select(p => p.Name))}"));

                foreach (var (world, model) in Worlds)
                    foreach (var c in Cases)
                    {
                        var runs = Evaluate(net, c.Scenario, model, policies, TestSeed, testSeeds);
                        for (var p = 0; p < policies.Count; p++)
                        {
                            var own = runs[p];
                            MeanCi Diff(Func<ExperimentMetrics, double> f, ExperimentMetrics[] other) =>
                                MeanCi.FromSamples(own.Select((m, i) => f(m) - f(other[i])).ToList());
                            var (dw, dcv, dd, de, dt, dc) = (Diff(m => m.MeanWaitSec, runs[0]), Diff(m => m.HeadwayCv, runs[0]), Diff(m => m.HeadwayDeviation, runs[0]),
                                Diff(m => m.BunchingEpisodes, runs[0]), Diff(m => m.MeanTripTimeSec, runs[0]), Diff(m => HoldingTrainer.Cost(m, w), runs[0]));
                            var rl = Diff(m => -HoldingTrainer.Cost(m, w), runs[^1]);   // RL (last policy) minus this one; negative = RL better
                            csv.AppendLine(string.Create(CultureInfo.InvariantCulture,
                                $"{w},{world},{c.Name},{(c.Trained ? "yes" : "no")},\"{policies[p].Name}\",{own.Average(m => m.MeanWaitSec):0.##},{dw.Mean:0.##},{dw.HalfWidth95:0.##},{own.Average(m => m.HeadwayCv):0.####},{dcv.Mean:0.####},{dcv.HalfWidth95:0.####},{own.Average(m => m.HeadwayDeviation):0.####},{dd.Mean:0.####},{dd.HalfWidth95:0.####},{own.Average(m => m.BunchingEpisodes):0.##},{de.Mean:0.##},{de.HalfWidth95:0.##},{dt.Mean:0.##},{dt.HalfWidth95:0.##},{dc.Mean:0.##},{dc.HalfWidth95:0.##},{rl.Mean:0.##},{rl.HalfWidth95:0.##}"));
                        }
                    }
            }
            await File.WriteAllTextAsync(Path.Combine(outDir, "stage4-rl.csv"), csv.ToString());
            await File.WriteAllTextAsync(Path.Combine(outDir, "stage4-rl-learning-curve.csv"), curve.ToString());
            Console.Error.WriteLine($"wrote {outDir}");
            return 0;
        }

        /// <summary>Metrics per policy and seed; seeds run in parallel and see the same draws under every policy.</summary>
        private static ExperimentMetrics[][] Evaluate(TransitNetwork net, SimulationScenario sc, SimulationOptions model,
            IReadOnlyList<IHoldingPolicy> policies, int firstSeed, int seeds)
        {
            var perSeed = new IReadOnlyList<PolicySummary>[seeds];
            var stops = new DefaultControlStopSelector(net);
            Parallel.For(0, seeds, k => perSeed[k] = ExperimentRunner.Run(net, sc, model with { Seed = firstSeed + k }, policies, 1, stops));
            return policies.Select((_, p) => perSeed.Select(s => s[p].PerSeed[0]).ToArray()).ToArray();
        }
    }
}
