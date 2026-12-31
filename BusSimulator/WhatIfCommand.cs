using System.Globalization;
using System.Text;
using Tursib.Transit.Experiments;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;
using Tursib.Transit.WhatIf;

namespace BusSimulator
{
    /// <summary><c>whatif</c>: tries a service change on one line and prints it next to today's timetable.</summary>
    static class WhatIfCommand
    {
        private const string Usage = """
            Usage: whatif --network <file.json> --route N [--dir 0] --from 07:00 --to 10:00 [--seeds 30] [--demand 1]
                          [--headway <seconds>] [--extra <trips>] [--close <firstStopId>-<lastStopId>:<detourSec>] [--out file.md]
            """;

        public static async Task<int> RunAsync(string[] args)
        {
            string? network = null, outPath = null;
            int route = -1, dir = 0, from = -1, to = -1, seeds = 30;
            var options = SimulationOptions.Calibrated;
            var changes = new List<ServiceChange>();
            static int Int(string v) => int.Parse(v, CultureInfo.InvariantCulture);
            try
            {
                if (args.Length % 2 != 0) throw new ArgumentException("every option needs a value");
                for (var i = 0; i < args.Length; i += 2)
                {
                    var v = args[i + 1];
                    switch (args[i])
                    {
                        case "--network": network = v; break;
                        case "--route": route = Int(v); break;
                        case "--dir": dir = Int(v); break;
                        case "--from": from = ExperimentArgs.ParseTime(args[i], v); break;
                        case "--to": to = ExperimentArgs.ParseTime(args[i], v); break;
                        case "--seeds": seeds = Int(v); break;
                        case "--demand": options = options with { DemandMultiplier = double.Parse(v, CultureInfo.InvariantCulture) }; break;
                        case "--headway": changes.Add(new SetHeadway(Int(v))); break;
                        case "--extra": changes.Add(new AddTrips(Int(v))); break;
                        case "--close":
                            var parts = v.Split('-', ':');
                            if (parts.Length != 3) throw new ArgumentException($"'{v}' is not <firstStopId>-<lastStopId>:<detourSec>");
                            changes.Add(new CloseStreet(Int(parts[0]), Int(parts[1]), Int(parts[2])));
                            break;
                        case "--out": outPath = v; break;
                        default: throw new ArgumentException($"unknown option '{args[i]}'");
                    }
                }
                if (network is null || route < 0 || from < 0 || to < 0) throw new ArgumentException("--network, --route, --from and --to are required");

                var net = await ExperimentCommand.ReadNetworkFileAsync(network);
                var text = Render(WhatIfRunner.Run(net, new WhatIfRequest(route, dir, from, to, changes), options, seeds), changes);
                Console.WriteLine(text);
                if (outPath is not null) await File.WriteAllTextAsync(outPath, text);
                return 0;
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or IOException)
            {
                Console.Error.WriteLine($"error: {ex.Message}\n\n{Usage}");
                return 2;
            }
        }

        private static string Render(WhatIfResult r, IReadOnlyList<ServiceChange> changes)
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine($"Schimbare: {string.Join("; ", changes)}. {r.Seeds} semințe, model calibrat, fără holding.").AppendLine();
            sb.AppendLine("| Indicator | Azi | Cu schimbarea | Diferență (IC 95%) |").AppendLine("|---|---:|---:|---:|");
            void Count(string name, double a, double b, string f) =>
                sb.AppendLine($"| {name} | {a.ToString(f, c)} | {b.ToString(f, c)} | {(b - a).ToString("+" + f + ";-" + f + ";0", c)} |");
            void Mean(string name, MeanCi a, MeanCi b, MeanCi d, string f) =>
                sb.AppendLine($"| {name} | {a.Mean.ToString(f, c)} | {b.Mean.ToString(f, c)} | {d.Mean.ToString("+" + f + ";-" + f + ";0", c)} ± {d.HalfWidth95.ToString(f, c)} |");
            Count("Curse", r.Today.Trips, r.Changed.Trips, "0");
            Count("Autobuze simultan (un sens)", r.Today.PeakBuses, r.Changed.PeakBuses, "0");
            Count("Vehicul-km (fără ocol)", r.Today.VehicleKm, r.Changed.VehicleKm, "0.0");
            Mean("Așteptare medie (s)", r.Today.MeanWaitSec, r.Changed.MeanWaitSec, r.DeltaWaitSec, "0.0");
            Mean("Timp de cursă (s)", r.Today.TripTimeSec, r.Changed.TripTimeSec, r.DeltaTripTimeSec, "0.0");
            Mean("CV al intervalelor", r.Today.HeadwayCv, r.Changed.HeadwayCv, r.DeltaHeadwayCv, "0.000");
            Mean("Episoade de bunching", r.Today.BunchingEpisodes, r.Changed.BunchingEpisodes, r.DeltaBunchingEpisodes, "0.00");
            foreach (var s in r.ClosedStops)
                sb.AppendLine().Append(string.Create(c, $"- Stație închisă: {s.Name} ({s.StopId}), ~{s.PassengersPerHour:0} pasageri/oră în model, {s.WalkM:0} m până la cea mai apropiată stație deschisă"));
            return sb.AppendLine().ToString();
        }
    }
}
