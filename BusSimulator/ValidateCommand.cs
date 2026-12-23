using System.Globalization;
using System.Text;
using System.Text.Json;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Headways;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;
using Tursib.Transit.Validation;

namespace BusSimulator
{
    /// <summary>
    /// <c>dotnet run --project BusSimulator -- validate ...</c>: replays recorded real positions through
    /// the trip matcher and the headway code, simulates the same lines and hours, sends the simulated
    /// positions through the same code and prints both side by side. Offline; prints aggregates only
    /// (no vehicle ids).
    /// </summary>
    static class ValidateCommand
    {
        public const string Usage = """
            Usage: validate --network <file.json> --recording <file.jsonl.gz> [--from HH:MM] [--to HH:MM]
                            [--seeds 10] [--calibrated cv=0.2,pax=0.2,base=8,board=2.5,max=20]
                            [--noise 0] [--zone 40] [--out file.md]
              --from/--to    part of the recording to use (default: all of it).
              --seeds        simulated evenings per variant.
              --calibrated   adds a variant with these simulator settings (missing ones keep the default).
              --noise        GPS noise added to simulated positions, metres (standard deviation per axis).
              --zone         half-length of the zone around a stop, metres.
            """;

        private const int SparseHeadwaySec = 1200;

        /// <summary>One column of the comparison: the recording, or a simulator variant over several seeds.</summary>
        private sealed record Column(string Name, IReadOnlyList<(ReplayMetrics Metrics, MatchQuality Quality)> Runs)
        {
            public double[] Pool(Func<ReplayMetrics, double[]> of) => Runs.SelectMany(r => of(r.Metrics)).ToArray();

            /// <summary>One value per run: the value itself, or mean [min–max] over the seeds. NaN = not computable.</summary>
            public string PerRun(Func<(ReplayMetrics Metrics, MatchQuality Quality), double> of, string format)
            {
                var values = Runs.Select(of).Where(v => !double.IsNaN(v)).ToArray();
                if (values.Length == 0) return "–";
                return values.Length == 1
                    ? F(values[0], format)
                    : $"{F(values.Average(), format)} [{F(values.Min(), format)}–{F(values.Max(), format)}]";
            }
        }

        public static async Task<int> RunAsync(string[] args)
        {
            string? network = null, recordingPath = null, outPath = null;
            int? from = null, to = null;
            var seeds = 10;
            double noise = 0, zone = 40;
            SimulationOptions? calibrated = null;
            try
            {
                for (var i = 0; i < args.Length; i += 2)
                {
                    var value = i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"missing value for {args[i]}");
                    switch (args[i])
                    {
                        case "--network": network = value; break;
                        case "--recording": recordingPath = value; break;
                        case "--from": from = Time(value); break;
                        case "--to": to = Time(value); break;
                        case "--seeds": seeds = Math.Max(1, (int)Number(value)); break;
                        case "--noise": noise = Number(value); break;
                        case "--zone": zone = Number(value); break;
                        case "--calibrated": calibrated = ParseSimulator(value); break;
                        case "--out": outPath = value; break;
                        default: throw new ArgumentException($"unknown option '{args[i]}'");
                    }
                }
                if (network is null || recordingPath is null) throw new ArgumentException("--network and --recording are required");
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine($"error: {ex.Message}\n\n{Usage}");
                return 2;
            }

            TransitNetwork net;
            await using (var stream = File.OpenRead(network))
                net = TransitNetwork.FromDto(await JsonSerializer.DeserializeAsync<TransitNetworkDto>(stream,
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException("empty network"));

            var clock = ServiceClock.Bucharest();
            var recording = PositionRecording.Read(recordingPath, net);
            var snapshots = recording.SnapshotUnix.Select(u => (Unix: u, clock.At(u).Date, clock.At(u).Sec))
                .Where(s => s.Date == net.ServiceDate && s.Sec >= (from ?? 0) && s.Sec <= (to ?? int.MaxValue)).ToList();
            if (snapshots.Count < 2)
            {
                Console.Error.WriteLine($"error: no answers of {net.ServiceDate:yyyy-MM-dd} in this interval.");
                return 1;
            }
            int fromSec = snapshots.Min(s => s.Sec), toSec = snapshots.Max(s => s.Sec);
            var midnight = snapshots[0].Unix - snapshots[0].Sec;
            var reports = recording.Reports.Where(r => r.UnixTime >= midnight + fromSec - 5 && r.UnixTime <= midnight + toSec).ToList();
            var options = new ReplayOptions(StopZoneM: zone);

            (ReplayMetrics, MatchQuality) Measure(IEnumerable<PositionReport> positions)
            {
                var replay = PositionReplay.Run(positions, net, clock, options);
                var metrics = ReplayMetrics.Compute(replay, net, fromSec, toSec, options);
                return (metrics, MatchQuality.Compute(replay, metrics, net, fromSec, toSec, options));
            }

            Console.Error.WriteLine($"recording: {snapshots.Count} answers, {reports.Count} positions, {GtfsTime.Format(fromSec)}-{GtfsTime.Format(toSec)}");
            var real = new Column("Real", [Measure(reports)]);
            var routes = reports.Select(r => r.RouteId).OfType<int>().Distinct().Order().ToList();
            var seconds = snapshots.Select(s => s.Sec).Distinct().Order().ToList();

            var trueDwell = new Dictionary<string, double>();
            Column Simulate(string name, SimulationOptions sim, int runs)
            {
                var results = new List<(ReplayMetrics, MatchQuality)>();
                var dwell = new List<double>();
                for (var seed = 1; seed <= runs; seed++)
                {
                    Console.Error.WriteLine($"{name}: seed {seed}/{runs}");
                    var feed = SimulatedFeed.Generate(net, routes, seconds, midnight, sim with { Seed = seed }, noise);
                    dwell.AddRange(feed.StopEvents
                        .Where(e => e.DepSec >= fromSec && e.DepSec <= toSec && e.StopIndex > 0 && e.DepSec > e.ArrSec)
                        .Select(e => e.DepSec - e.ArrSec));
                    results.Add(Measure(feed.Reports));
                }
                trueDwell[name] = dwell.Count > 0 ? dwell.Average() : 0;
                return new Column(name, results);
            }

            // The timetable driven exactly: what these measurements read when nothing deviates.
            var exact = new SimulationOptions(TravelTimeCv: 0, PaxPerMinPerStop: 0, DwellBaseSec: 10, MaxSpeedMps: 40);
            var columns = new List<Column> { real, Simulate("Orar exact", exact, 1), Simulate("Simulator (implicit)", new SimulationOptions(), seeds) };
            if (calibrated is not null) columns.Add(Simulate("Simulator (calibrat)", calibrated, seeds));

            // On lines that run rarely, the nearest trip in time is not in doubt, so their delays are the reliable ones.
            var sparse = routes.Where(r => net.TripsFor(r).Where(t => t.StartSec >= fromSec && t.StartSec <= toSec)
                .GroupBy(t => t.DirectionId).All(g => g.Count() < 2 || (g.Max(t => t.StartSec) - g.Min(t => t.StartSec)) / (g.Count() - 1) >= SparseHeadwaySec)).ToHashSet();
            var markdown = Render(recording, net, fromSec, toSec, snapshots.Count, columns, trueDwell, sparse, ReportedStopHeadways.CvByRoute(reports, net));
            Console.WriteLine(markdown);
            if (outPath is not null) await File.WriteAllTextAsync(outPath, markdown);
            return 0;
        }

        private static string Render(PositionRecording rec, TransitNetwork net, int fromSec, int toSec, int answers,
            IReadOnlyList<Column> columns, IReadOnlyDictionary<string, double> trueDwell, IReadOnlySet<int> sparse,
            IReadOnlyDictionary<int, (double Cv, int Headways)> reportedStops)
        {
            var sb = new StringBuilder();
            var hours = (toSec - fromSec) / 3600.0;
            var real = columns[0].Runs[0];
            sb.AppendLine($"Interval: {net.ServiceDate:yyyy-MM-dd}, {GtfsTime.Format(fromSec)}–{GtfsTime.Format(toSec)} ({F(hours, "0.00")} h), "
                          + $"{answers} răspunsuri, {real.Quality.Positions} poziții noi. Tot fișierul: {rec.RawRows} rânduri brute "
                          + $"({rec.DeadRows} moarte), {F(rec.RowsPerAnswer, "0.0")} vehicule per răspuns (maxim {rec.VehiclesPerAnswerMax}).");
            sb.AppendLine();
            sb.AppendLine("Linii fără curse în rețea (vehicule): " + (rec.UnknownLines.Count == 0 ? "niciuna"
                : string.Join(", ", rec.UnknownLines.OrderBy(u => u.Key, StringComparer.Ordinal).Select(u => $"{u.Key} ({u.Value})"))) + ".");
            sb.AppendLine();

            sb.AppendLine("### Potrivirea");
            sb.AppendLine();
            Header(sb, columns);
            Row(sb, "Vehicule", columns, c => c.PerRun(r => r.Quality.Vehicles, "0"));
            Row(sb, "Vehicule cu linie cunoscută", columns, c => c.PerRun(r => r.Quality.KnownLineVehicles, "0"));
            Row(sb, "Vehicule potrivite în ≥ 50% din poziții", columns, c => c.PerRun(r => r.Quality.MostlyMatchedVehicles, "0"));
            foreach (var (outcome, label) in new[]
                     {
                         (MatchOutcome.Matched, "Poziții potrivite"), (MatchOutcome.UnknownLine, "Nepotrivite: linie necunoscută"),
                         (MatchOutcome.OutsideSchedule, "Nepotrivite: în afara orarului"), (MatchOutcome.OffRoute, "Nepotrivite: în afara traseului (> 60 m)"),
                         (MatchOutcome.WrongHeading, "Nepotrivite: sens incompatibil"), (MatchOutcome.Unsettled, "Nepotrivite: nestabilizat"),
                     })
                Row(sb, label, columns, c => c.PerRun(r => 100.0 * r.Quality.Outcomes.GetValueOrDefault(outcome) / Math.Max(1, r.Quality.Positions), "0.0") + "%");
            Row(sb, "Abatere de la shape, poziții potrivite (m), mediană / P90", columns, c => $"{F(c.Runs.Average(r => r.Quality.MatchedOffsetM.P50), "0.0")} / {F(c.Runs.Average(r => r.Quality.MatchedOffsetM.P90), "0.0")}");
            Row(sb, "Abatere de la cel mai apropiat shape al liniei (m), mediană / P90", columns, c => $"{F(c.Runs.Average(r => r.Quality.AnyOffsetM.P50), "0.0")} / {F(c.Runs.Average(r => r.Quality.AnyOffsetM.P90), "0.0")}");
            Row(sb, "Schimbări de cursă în mers, pe oră-vehicul", columns, c => c.PerRun(r => r.Quality.MidRunTripChanges / Math.Max(1e-9, r.Quality.MatchedVehicleHours), "0.00"));
            Row(sb, "Schimbări de sens înainte de 90% din traseu, pe oră-vehicul", columns, c => c.PerRun(r => r.Quality.EarlyDirectionChanges / Math.Max(1e-9, r.Quality.MatchedVehicleHours), "0.00"));
            Row(sb, "Poziții pe o cursă ținută și de alt vehicul", columns, c => c.PerRun(r => 100 * r.Quality.SharedTripShare, "0.0") + "%");
            Row(sb, "Curse programate complet în interval", columns, c => c.PerRun(r => r.Quality.ScheduledTrips, "0"));
            Row(sb, "din care observate (≥ 50% din stații)", columns, c => c.PerRun(r => 100.0 * r.Quality.ObservedTrips / Math.Max(1, r.Quality.ScheduledTrips), "0.0") + "%");
            Row(sb, "Întârziere implicată, toate pozițiile (s), P10 / mediană / P90", columns, c => $"{F(c.Runs.Average(r => r.Quality.DelaySec.P10), "0")} / {F(c.Runs.Average(r => r.Quality.DelaySec.P50), "0")} / {F(c.Runs.Average(r => r.Quality.DelaySec.P90), "0")}");
            Row(sb, "Poziții cu stație raportată cunoscută", columns, c => c.PerRun(r => r.Quality.StopChecked, "0"));
            Row(sb, "Stația raportată = stația următoare potrivită", columns, c => c.PerRun(r => 100 * r.Quality.StopIsNext, "0.0") + "%");
            Row(sb, "Stația raportată = stația tocmai trecută", columns, c => c.PerRun(r => 100 * r.Quality.StopIsPrevious, "0.0") + "%");
            Row(sb, "Stația raportată la cel mult o stație distanță", columns, c => c.PerRun(r => 100 * r.Quality.StopWithinOne, "0.0") + "%");
            Row(sb, "Stația raportată e pe traseul cursei", columns, c => c.PerRun(r => 100 * r.Quality.StopOnPattern, "0.0") + "%");
            Row(sb, "Stația raportată e doar pe sensul opus", columns, c => c.PerRun(r => 100 * r.Quality.StopOnlyOppositeDirection, "0.0") + "%");
            Row(sb, "Cursa corectă (adevăr cunoscut doar în simulare)", columns, c => c.Runs[0].Quality.CorrectTripShare is null ? "necunoscut" : c.PerRun(r => 100 * r.Quality.CorrectTripShare!.Value, "0.0") + "%");
            sb.AppendLine();

            sb.AppendLine("### Distribuții");
            sb.AppendLine();
            sb.AppendLine("Fiecare celulă: P10 / **mediană** / P90 (media); n = valori, KS = distanța Kolmogorov–Smirnov față de real.");
            sb.AppendLine();
            Header(sb, columns);
            Distributions(sb, "Viteza în mers (km/h)", columns, m => m.MovingKmh, "0.0");
            Distributions(sb, "Viteza între stații (km/h)", columns, m => m.BetweenStopsKmh, "0.0");
            Distributions(sb, "CV al timpului de mers pe tronson", columns, m => m.SegmentTimeCv, "0.00");
            Distributions(sb, "Staționare în stație, toate trecerile (s)", columns, m => m.DwellSec, "0");
            Distributions(sb, "Staționare în stație, doar opririle (s)", columns, m => m.DwellSec.Where(d => d > 0).ToArray(), "0");
            Distributions(sb, "Întârziere la prima stație (s)", columns, m => m.StartDelaySec, "0");
            Distributions(sb, "Întârziere la stațiile intermediare (s)", columns, m => m.DelaySec, "0");
            Distributions(sb, $"Idem, doar cele {sparse.Count} linii la ≥ 20 min: prima stație (s)", columns, m => m.Visits.Where(v => v.StopIndex == 0 && sparse.Contains(v.RouteId)).Select(v => v.DelaySec).ToArray(), "0");
            Distributions(sb, "Idem, aceleași linii: stațiile intermediare (s)", columns, m => m.Visits.Where(v => v.StopIndex > 0 && sparse.Contains(v.RouteId)).Select(v => v.DelaySec).ToArray(), "0");
            Distributions(sb, "Durată reală / programată (porțiuni ≥ 10 min)", columns, m => m.TimeRatio, "0.00");
            Distributions(sb, "Headway (s)", columns, m => m.HeadwaySec, "0");
            Distributions(sb, "Headway / headway programat", columns, m => m.HeadwayRatio, "0.00");
            Row(sb, "Treceri fără oprire măsurabilă", columns, c => c.PerRun(r => 100.0 * r.Metrics.DwellSec.Count(d => d <= 0) / Math.Max(1, r.Metrics.DwellSec.Length), "0.0") + "%");
            Row(sb, "Dwell mediu adevărat al simulatorului (s)", columns, c => trueDwell.TryGetValue(c.Name, out var d) ? F(d, "0.0") : "–");
            Row(sb, "Dwell în plus pe secundă de headway (± eroare standard)", columns, c => $"{F(c.Runs.Average(r => r.Metrics.DwellFeedback.SecPerHeadwaySec), "0.0000")} ± {F(c.Runs.Average(r => r.Metrics.DwellFeedback.StandardError), "0.0000")}");
            Row(sb, "Tronsoane parcurse cu peste 14 m/s (50,4 km/h)", columns, c => c.PerRun(r => 100.0 * r.Metrics.BetweenStopsKmh.Count(v => v > 50.4) / Math.Max(1, r.Metrics.BetweenStopsKmh.Length), "0.0") + "%");
            Row(sb, "Timp staționat în stații", columns, c => c.PerRun(r => 100 * r.Metrics.StandingAtStopsShare, "0.0") + "%");
            Row(sb, "Timp staționat în afara stațiilor", columns, c => c.PerRun(r => 100 * r.Metrics.StandingElsewhereShare, "0.0") + "%");
            Row(sb, "Headway sub 0,25 din cel programat", columns, c => c.PerRun(r => 100.0 * r.Metrics.HeadwayRatio.Count(x => x < 0.25) / Math.Max(1, r.Metrics.HeadwayRatio.Length), "0.0") + "%");
            Row(sb, "Episoade de bunching pe oră (toate)", columns, c => c.PerRun(r => r.Metrics.Episodes.Count / hours, "0.0"));
            Row(sb, "Episoade de bunching pe oră (severitate Bunched)", columns, c => c.PerRun(r => r.Metrics.Episodes.Count(e => e.Severity == BunchingSeverity.Bunched) / hours, "0.0"));
            Row(sb, "Durata unui episod (s), mediană", columns, c => F(Distribution.Of(c.Runs.SelectMany(r => r.Metrics.Episodes).Select(e => (double)e.DurationSec)).P50, "0"));
            Row(sb, "Episoade în care autobuzele ajung la < 150 m", columns, c => F(100.0 * c.Runs.SelectMany(r => r.Metrics.Episodes).Count(e => e.MinDistanceM < 150) / Math.Max(1, c.Runs.Sum(r => r.Metrics.Episodes.Count)), "0") + "%");
            Row(sb, "Episoade deschise cu urmăritorul pe o cursă încă neîncepută", columns, c => F(c.Runs.Sum(r => r.Quality.EpisodeFollowerNotDueShare * r.Metrics.Episodes.Count) * 100 / Math.Max(1, c.Runs.Sum(r => r.Metrics.Episodes.Count)), "0") + "%");
            sb.AppendLine();

            sb.AppendLine("### Linii frecvente (cel puțin 100 de headway-uri observate în realitate)");
            sb.AppendLine();
            sb.AppendLine("| Linia | Headway-uri (real) | Headway median programat / real (s) | CV orar | CV real din stația raportată | " + string.Join(" | ", columns.Select(c => $"CV {c.Name}"))
                          + " | " + string.Join(" | ", columns.Select(c => $"Episoade/h {c.Name}")) + " |");
            sb.AppendLine("|---:|" + string.Concat(Enumerable.Repeat("---:|", 4 + 2 * columns.Count)));
            foreach (var route in real.Metrics.Routes.Where(r => r.Headways >= 100).OrderBy(r => r.MedianScheduledSec).ThenBy(r => r.RouteId))
            {
                var cv = columns.Select(c => c.PerRun(r => r.Metrics.Routes.FirstOrDefault(x => x.RouteId == route.RouteId)?.HeadwayCv ?? double.NaN, "0.00"));
                var episodes = columns.Select(c => c.PerRun(r => r.Metrics.Episodes.Count(e => e.RouteId == route.RouteId) / hours, "0.0"));
                sb.AppendLine($"| {route.RouteId} | {route.Headways} | {F(route.MedianScheduledSec, "0")} / {F(route.MedianHeadwaySec, "0")} | {F(route.ScheduledCv, "0.00")} | {F(reportedStops.TryGetValue(route.RouteId, out var reported) ? reported.Cv : double.NaN, "0.00")} | "
                              + string.Join(" | ", cv) + " | " + string.Join(" | ", episodes) + " |");
            }
            return sb.ToString();
        }

        private static void Header(StringBuilder sb, IReadOnlyList<Column> columns)
        {
            sb.AppendLine("| | " + string.Join(" | ", columns.Select(c => c.Runs.Count > 1 ? $"{c.Name}, {c.Runs.Count} semințe" : c.Name)) + " |");
            sb.AppendLine("|---|" + string.Concat(Enumerable.Repeat("---:|", columns.Count)));
        }

        private static void Row(StringBuilder sb, string label, IReadOnlyList<Column> columns, Func<Column, string> cell) =>
            sb.AppendLine($"| {label} | " + string.Join(" | ", columns.Select(cell)) + " |");

        private static void Distributions(StringBuilder sb, string label, IReadOnlyList<Column> columns, Func<ReplayMetrics, double[]> of, string format)
        {
            var reference = columns[0].Pool(of);
            Row(sb, label, columns, c =>
            {
                var values = c.Pool(of);
                var d = Distribution.Of(values);
                var ks = c == columns[0] ? "" : $"; KS {F(Distribution.KsDistance(reference, values), "0.00")}";
                return $"{F(d.P10, format)} / **{F(d.P50, format)}** / {F(d.P90, format)} ({F(d.Mean, format)}); n {d.Count}{ks}";
            });
        }

        private static string F(double v, string format) => double.IsNaN(v) ? "–" : v.ToString(format, CultureInfo.InvariantCulture);

        private static double Number(string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : throw new ArgumentException($"'{value}' is not a number");

        private static int Time(string value)
        {
            var p = value.Split(':');
            return p.Length == 2 && int.TryParse(p[0], out var h) && int.TryParse(p[1], out var m) && m < 60
                ? h * 3600 + m * 60
                : throw new ArgumentException($"'{value}' is not HH:MM");
        }

        internal static SimulationOptions ParseSimulator(string value)
        {
            var o = new SimulationOptions();
            foreach (var item in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var pair = item.Split('=');
                var v = Number(pair.Length == 2 ? pair[1] : throw new ArgumentException($"'{item}' is not key=value"));
                o = pair[0] switch
                {
                    "cv" => o with { TravelTimeCv = v },
                    "pax" => o with { PaxPerMinPerStop = v },
                    "base" => o with { DwellBaseSec = v },
                    "board" => o with { BoardSecPerPax = v },
                    "max" => o with { MaxSpeedMps = v },
                    "late" => o with { TerminalDelayMedianSec = v },
                    "sigma" => o with { TerminalDelaySigma = v },
                    "latemax" => o with { TerminalDelayMaxSec = v },
                    _ => throw new ArgumentException($"unknown simulator setting '{pair[0]}' (cv, pax, base, board, max, late, sigma, latemax)"),
                };
            }
            return o;
        }
    }
}
