using System.Globalization;
using System.Text;
using System.Text.Json;
using Tursib.Transit.Control;
using Tursib.Transit.Experiments;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;

namespace BusSimulator
{
    /// <summary>
    /// <c>dotnet run --project BusSimulator -- experiment ...</c>: the offline stage-4B experiment.
    /// Runs one route/direction/time window under no control and the holding policies over many
    /// seeds (common random numbers), entirely in process — no Firebase, MQTT or Kafka — and prints
    /// (and optionally saves) the Markdown tables. Accelerated runs cannot go through Kafka because
    /// the ingestion validator rejects non-fresh timestamps (ADR-006).
    /// </summary>
    static class ExperimentCommand
    {
        public const string Usage = """
            Usage: experiment --network <file.json | http(s)://backend | synthetic[:stops[:headwaySec]]>
                              [--route N] [--dir 0] --from 07:00 --to 10:00 [--seeds 30] [--seed 1]
                              [--perturb delay:<tripId>@<stopIdx>:180]... [--demand 1.5] [--model cv=0.2,pax=0.35,base=3,late=34,sigma=1.84] [--terminal-hold no]
                              [--policies none,threshold[:alpha:max],daganzo[:slack:alpha:max]]
                              [--date yyyy-MM-dd] [--out file.md] [--csv file.csv]
              --network   TransitNetworkDto JSON file, a backend base URL (GET {url}/api/twin/network),
                          or 'synthetic' (regular line, default 12 stops, 600 s headway).
              --perturb   delay:<tripId>@<stopIdx>:<sec> | cancel:<tripId> | extra:<tripId>:<shiftSec>; repeatable.
              --policies  comma list; the first one is the baseline of the paired differences
                          (default none,threshold,daganzo).
            """;

        public static async Task<int> RunAsync(string[] args)
        {
            ExperimentArgs parsed;
            try
            {
                parsed = ExperimentArgs.Parse(args);
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine($"error: {ex.Message}\n");
                Console.Error.WriteLine(Usage);
                return 2;
            }

            TransitNetwork net;
            try
            {
                net = await LoadNetworkAsync(parsed);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"error: could not load the network: {ex.Message}");
                return 1;
            }

            var routeId = parsed.RouteId ?? (net.RouteIds.Count == 1 ? net.RouteIds.First() : -1);
            if (!net.RouteIds.Contains(routeId))
            {
                Console.Error.WriteLine($"error: route {(parsed.RouteId?.ToString() ?? "(none)")} not in the network "
                                        + $"(routes: {string.Join(", ", net.RouteIds.Take(30))}). Use --route.");
                return 1;
            }

            var scenario = new SimulationScenario([routeId], parsed.DirectionId, parsed.FromSec, parsed.ToSec, parsed.Perturbations);
            var tripsInScope = net.TripsFor(routeId, parsed.DirectionId)
                .Count(t => t.StartSec >= parsed.FromSec && t.StartSec <= parsed.ToSec);
            if (tripsInScope < 2)
            {
                Console.Error.WriteLine($"error: only {tripsInScope} trip(s) of route {routeId} start in {GtfsTime.Format(parsed.FromSec)}-{GtfsTime.Format(parsed.ToSec)}.");
                return 1;
            }
            var problems = ExperimentRunner.IneffectivePerturbations(net, scenario);
            if (problems.Count > 0)
            {
                foreach (var problem in problems) Console.Error.WriteLine($"error: --perturb: {problem}.");
                return 1;
            }

            var options = parsed.Model with { Seed = parsed.Seed, DemandMultiplier = parsed.Demand };
            Console.Error.WriteLine($"experiment: route {routeId}, {tripsInScope} trips, {GtfsTime.Format(parsed.FromSec)}-{GtfsTime.Format(parsed.ToSec)}, "
                                    + $"{parsed.Seeds} seeds from {parsed.Seed}, demand x{parsed.Demand.ToString(CultureInfo.InvariantCulture)}, "
                                    + $"{parsed.Policies.Count} policies");

            var summaries = ExperimentRunner.Run(net, scenario, options, parsed.Policies, parsed.Seeds,
                new DefaultControlStopSelector(net, parsed.TerminalHold));
            var markdown = Render(parsed, routeId, tripsInScope, summaries);

            Console.WriteLine(markdown);
            if (parsed.OutPath is not null)
            {
                await File.WriteAllTextAsync(parsed.OutPath, markdown);
                Console.Error.WriteLine($"wrote {parsed.OutPath}");
            }
            if (parsed.CsvPath is not null)
            {
                await File.WriteAllTextAsync(parsed.CsvPath, ExperimentReport.ToCsv(summaries));
                Console.Error.WriteLine($"wrote {parsed.CsvPath}");
            }
            return 0;
        }

        private static string Render(ExperimentArgs a, int routeId, int trips, IReadOnlyList<PolicySummary> summaries)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Linia {routeId}, direcția {(a.DirectionId?.ToString() ?? "toate")}, cursele care pornesc între "
                          + $"{GtfsTime.Format(a.FromSec)} și {GtfsTime.Format(a.ToSec)} ({trips} curse), "
                          + $"{a.Seeds} replicări (semințe {a.Seed}..{a.Seed + a.Seeds - 1}), multiplicator de cerere {a.Demand.ToString(CultureInfo.InvariantCulture)}, "
                          + $"model {a.ModelText ?? "implicit"}{(a.TerminalHold ? "" : ", fără reținere la capăt")}.");
            sb.AppendLine();
            sb.AppendLine("Perturbări: " + (a.Perturbations.Count == 0 ? "niciuna" : string.Join("; ", a.Perturbations.Select(Describe))));
            sb.AppendLine();
            sb.Append(ExperimentReport.ToMarkdown(summaries));
            sb.AppendLine();
            sb.Append(ExperimentReport.TimetableToMarkdown(summaries));
            return sb.ToString();
        }

        private static string Describe(Perturbation p) => p switch
        {
            DelayInjection d => $"+{d.ExtraSec} s la stația {d.StopIndex} a cursei {d.TripId}",
            CancelTrip c => $"cursa {c.TripId} anulată",
            ExtraTrip e => $"cursă suplimentară după {e.TemplateTripId} (+{e.ShiftSec} s)",
            _ => p.ToString() ?? "?",
        };

        private static async Task<TransitNetwork> LoadNetworkAsync(ExperimentArgs a)
        {
            var source = a.Network;
            if (source.StartsWith("synthetic", StringComparison.OrdinalIgnoreCase))
            {
                var parts = source.Split(':', StringSplitOptions.TrimEntries);
                var stops = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 12;
                var headway = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 600;
                return SyntheticNetwork.Line(stops, headway);
            }

            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var baseUrl = source.TrimEnd('/');
                if (baseUrl.EndsWith("/api", StringComparison.OrdinalIgnoreCase)) baseUrl = baseUrl[..^4];
                var date = a.Date ?? ServiceClock.Bucharest(TimeSpan.Zero).At(DateTimeOffset.UtcNow).Item1;
                var url = $"{baseUrl}/api/twin/network?date={date:yyyy-MM-dd}";
                Console.Error.WriteLine($"GET {url}");
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
                var json = await http.GetStringAsync(url);
                var dto = JsonSerializer.Deserialize<TransitNetworkDto>(json, options)
                          ?? throw new InvalidDataException("The network response was empty.");
                return TransitNetwork.FromDto(dto);
            }

            return await ReadNetworkFileAsync(source);
        }

        /// <summary>Reads a <see cref="TransitNetworkDto"/> JSON file.</summary>
        internal static async Task<TransitNetwork> ReadNetworkFileAsync(string path)
        {
            await using var stream = File.OpenRead(path);
            var dto = await JsonSerializer.DeserializeAsync<TransitNetworkDto>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                      ?? throw new InvalidDataException($"{path} did not contain a network.");
            return TransitNetwork.FromDto(dto);
        }
    }

    /// <summary>Parsed <c>experiment</c> command line.</summary>
    sealed class ExperimentArgs
    {
        public string Network { get; private set; } = "";
        public int? RouteId { get; private set; }
        public int? DirectionId { get; private set; } = 0;
        public int FromSec { get; private set; }
        public int ToSec { get; private set; }
        public int Seeds { get; private set; } = 30;
        public int Seed { get; private set; } = 1;
        public double Demand { get; private set; } = 1.0;
            public SimulationOptions Model { get; private set; } = new();
            public string? ModelText { get; private set; }
            public bool TerminalHold { get; private set; } = true;
        public DateOnly? Date { get; private set; }
        public string? OutPath { get; private set; }
        public string? CsvPath { get; private set; }
        public List<Perturbation> Perturbations { get; } = [];
        public IReadOnlyList<IHoldingPolicy> Policies { get; private set; } =
            [NoControlPolicy.Instance, new ThresholdHoldingPolicy(), new DaganzoHoldingPolicy()];

        public static ExperimentArgs Parse(string[] args)
        {
            var r = new ExperimentArgs();
            bool hasFrom = false, hasTo = false;

            for (var i = 0; i < args.Length; i++)
            {
                var key = args[i];
                if (!key.StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException($"unexpected argument '{key}'");
                if (i + 1 >= args.Length) throw new ArgumentException($"missing value for {key}");
                var value = args[++i];

                switch (key)
                {
                    case "--network": r.Network = value; break;
                    case "--route": r.RouteId = ParseInt(key, value); break;
                    case "--dir": r.DirectionId = value.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : ParseInt(key, value); break;
                    case "--from": r.FromSec = ParseTime(key, value); hasFrom = true; break;
                    case "--to": r.ToSec = ParseTime(key, value); hasTo = true; break;
                    case "--seeds": r.Seeds = ParseInt(key, value); break;
                    case "--seed": r.Seed = ParseInt(key, value); break;
                    case "--demand": r.Demand = ParseDouble(key, value); break;
                    case "--model": r.Model = ValidateCommand.ParseSimulator(value); r.ModelText = value; break;
                    case "--terminal-hold": r.TerminalHold = value switch
                        {
                            "yes" => true,
                            "no" => false,
                            _ => throw new ArgumentException("--terminal-hold takes yes or no"),
                        };
                        break;
                    case "--date": r.Date = DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                        ? d : throw new ArgumentException($"{key}: '{value}' is not yyyy-MM-dd"); break;
                    case "--out": r.OutPath = value; break;
                    case "--csv": r.CsvPath = value; break;
                    case "--perturb": r.Perturbations.Add(ParsePerturbation(value)); break;
                    case "--policies": r.Policies = ParsePolicies(value); break;
                    default: throw new ArgumentException($"unknown option '{key}'");
                }
            }

            if (string.IsNullOrWhiteSpace(r.Network)) throw new ArgumentException("--network is required");
            if (r.RouteId is null && r.Network.StartsWith("synthetic", StringComparison.OrdinalIgnoreCase))
                r.RouteId = SyntheticNetwork.RouteId;
            if (!hasFrom || !hasTo) throw new ArgumentException("--from and --to are required (HH:MM)");
            if (r.ToSec <= r.FromSec) throw new ArgumentException("--to must be after --from");
            if (r.Seeds < 1) throw new ArgumentException("--seeds must be at least 1");
            if (!(r.Demand > 0)) throw new ArgumentException("--demand must be positive");
            return r;
        }

        private static int ParseInt(string key, string value) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v : throw new ArgumentException($"{key}: '{value}' is not an integer");

        private static double ParseDouble(string key, string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                ? v : throw new ArgumentException($"{key}: '{value}' is not a number");

        internal static int ParseTime(string key, string value)
        {
            var parts = value.Split(':');
            if (parts.Length is < 2 or > 3
                || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var h)
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m)
                || m > 59)
                throw new ArgumentException($"{key}: '{value}' is not HH:MM");
            var s = 0;
            if (parts.Length == 3 && (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out s) || s > 59))
                throw new ArgumentException($"{key}: '{value}' is not HH:MM");
            return h * 3600 + m * 60 + s;
        }

        /// <summary>delay:&lt;tripId&gt;@&lt;stopIdx&gt;:&lt;sec&gt; | cancel:&lt;tripId&gt; | extra:&lt;tripId&gt;:&lt;shiftSec&gt;</summary>
        public static Perturbation ParsePerturbation(string spec)
        {
            var colon = spec.IndexOf(':');
            if (colon <= 0) throw new ArgumentException($"--perturb: '{spec}' is not <kind>:<args>");
            var kind = spec[..colon].ToLowerInvariant();
            var rest = spec[(colon + 1)..];

            switch (kind)
            {
                case "delay":
                {
                    var lastColon = rest.LastIndexOf(':');
                    var at = lastColon > 0 ? rest.LastIndexOf('@', lastColon) : -1;
                    if (lastColon < 0 || at <= 0)
                        throw new ArgumentException($"--perturb: '{spec}' is not delay:<tripId>@<stopIdx>:<sec>");
                    return new DelayInjection(
                        rest[..at],
                        ParseInt("--perturb stop index", rest[(at + 1)..lastColon]),
                        ParseInt("--perturb seconds", rest[(lastColon + 1)..]));
                }
                case "cancel":
                    if (rest.Length == 0) throw new ArgumentException($"--perturb: '{spec}' has no trip id");
                    return new CancelTrip(rest);
                case "extra":
                {
                    var lastColon = rest.LastIndexOf(':');
                    if (lastColon <= 0) throw new ArgumentException($"--perturb: '{spec}' is not extra:<tripId>:<shiftSec>");
                    return new ExtraTrip(rest[..lastColon], ParseInt("--perturb shift", rest[(lastColon + 1)..]));
                }
                default:
                    throw new ArgumentException($"--perturb: unknown kind '{kind}' (delay, cancel, extra)");
            }
        }

        /// <summary>none | threshold[:alpha:max] | daganzo[:slack:alpha:max], comma separated.</summary>
        public static IReadOnlyList<IHoldingPolicy> ParsePolicies(string value)
        {
            var list = new List<IHoldingPolicy>();
            foreach (var item in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var parts = item.Split(':');
                var args = parts.Skip(1).Select(p => ParseDouble("--policies", p)).ToArray();
                switch (parts[0].ToLowerInvariant())
                {
                    case "none" or "no-control":
                        list.Add(NoControlPolicy.Instance);
                        break;
                    case "threshold":
                        list.Add(new ThresholdHoldingPolicy(
                            args.Length > 0 ? args[0] : 0.8, args.Length > 1 ? args[1] : 120));
                        break;
                    case "daganzo":
                        list.Add(new DaganzoHoldingPolicy(
                            args.Length > 0 ? args[0] : 60, args.Length > 1 ? args[1] : 0.6, args.Length > 2 ? args[2] : 180));
                        break;
                    default:
                        throw new ArgumentException($"--policies: unknown policy '{parts[0]}' (none, threshold, daganzo)");
                }
            }
            if (list.Count == 0) throw new ArgumentException("--policies is empty");
            return list;
        }
    }
}
