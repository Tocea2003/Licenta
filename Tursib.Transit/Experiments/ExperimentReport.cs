using System.Globalization;
using System.Text;

namespace Tursib.Transit.Experiments;

/// <summary>Renders experiment results as Markdown tables or CSV.</summary>
public static class ExperimentReport
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Cell(MeanCi ci, string format) =>
        double.IsNaN(ci.HalfWidth95)
            ? ci.Mean.ToString(format, Inv)
            : $"{ci.Mean.ToString(format, Inv)} ± {ci.HalfWidth95.ToString(format, Inv)}";

    private static string Signed(MeanCi ci, string format) =>
        double.IsNaN(ci.HalfWidth95)
            ? ci.Mean.ToString("+" + format + ";-" + format + ";0", Inv)
            : $"{ci.Mean.ToString("+" + format + ";-" + format + ";0", Inv)} ± {ci.HalfWidth95.ToString(format, Inv)}";

    /// <summary>
    /// Two tables: per-policy mean ± 95% CI over the seeds, and the paired difference to the
    /// first policy (a difference whose interval excludes 0 is significant at the 5% level).
    /// </summary>
    public static string ToMarkdown(IReadOnlyList<PolicySummary> summaries)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        var sb = new StringBuilder();

        sb.AppendLine("| Politică | Replicări | CV headway | Așteptare medie (s) | Așteptare în exces (s) | Episoade bunching | Hold mediu/cursă (s) | Timp mediu de cursă (s) |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var s in summaries)
            sb.AppendLine($"| {s.Policy} | {s.Seeds} | {Cell(s.HeadwayCv, "0.000")} | {Cell(s.MeanWaitSec, "0.0")} | {Cell(s.ExcessWaitSec, "0.0")} | {Cell(s.BunchingEpisodes, "0.00")} | {Cell(s.MeanHoldSec, "0.0")} | {Cell(s.MeanTripTimeSec, "0.0")} |");

        var paired = summaries.Where(s => s.PairedVsFirst is not null).ToList();
        if (paired.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"Diferențe pereche față de **{paired[0].PairedVsFirst!.Baseline}** (politică − bază, aceeași sămânță; medie ± IC 95%):");
            sb.AppendLine();
            sb.AppendLine("| Politică | Δ CV headway | Δ Așteptare medie (s) | Δ Așteptare în exces (s) | Δ Episoade bunching | Δ Hold mediu/cursă (s) | Δ Timp mediu de cursă (s) |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
            foreach (var s in paired)
            {
                var d = s.PairedVsFirst!;
                sb.AppendLine($"| {s.Policy} | {Signed(d.HeadwayCv, "0.000")} | {Signed(d.MeanWaitSec, "0.0")} | {Signed(d.ExcessWaitSec, "0.0")} | {Signed(d.BunchingEpisodes, "0.00")} | {Signed(d.MeanHoldSec, "0.0")} | {Signed(d.MeanTripTimeSec, "0.0")} |");
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// The timetable the run is measured against and the irregularity relative to it. Needed on a
    /// real line, whose uneven timetable has a headway CV of its own that no policy should remove.
    /// </summary>
    public static string TimetableToMarkdown(IReadOnlyList<PolicySummary> summaries)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        var sb = new StringBuilder();
        if (summaries.Count == 0) return "";

        var timetable = summaries[0].PerSeed[0]; // the timetable does not depend on policy or seed
        sb.AppendLine($"Orarul acelorași curse: CV headway {timetable.ScheduledHeadwayCv.ToString("0.000", Inv)}, "
                      + $"așteptare medie {timetable.ScheduledWaitSec.ToString("0.0", Inv)} s, "
                      + $"timp mediu de cursă {timetable.ScheduledTripTimeSec.ToString("0.0", Inv)} s.");
        sb.AppendLine();
        sb.AppendLine("| Politică | Abatere headway față de orar | Δ Abatere (pereche) |");
        sb.AppendLine("|---|---:|---:|");
        foreach (var s in summaries)
            sb.AppendLine($"| {s.Policy} | {Cell(s.HeadwayDeviation, "0.000")} | {(s.PairedVsFirst is { } d ? Signed(d.HeadwayDeviation, "0.000") : "–")} |");
        return sb.ToString();
    }

    /// <summary>One row per (policy, seed) with the raw per-run metrics, invariant culture.</summary>
    public static string ToCsv(IReadOnlyList<PolicySummary> summaries)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        var sb = new StringBuilder();
        sb.AppendLine("policy,seed,headway_cv,mean_wait_s,excess_wait_s,bunching_episodes,mean_hold_s,mean_trip_time_s,headway_deviation");
        foreach (var s in summaries)
            foreach (var m in s.PerSeed)
                sb.AppendLine(string.Join(',',
                    '"' + m.Policy.Replace("\"", "\"\"") + '"',
                    m.Seed.ToString(Inv),
                    m.HeadwayCv.ToString("R", Inv),
                    m.MeanWaitSec.ToString("R", Inv),
                    m.ExcessWaitSec.ToString("R", Inv),
                    m.BunchingEpisodes.ToString(Inv),
                    m.MeanHoldSec.ToString("R", Inv),
                    m.MeanTripTimeSec.ToString("R", Inv),
                    m.HeadwayDeviation.ToString("R", Inv)));
        return sb.ToString();
    }
}
