using Xunit;

namespace TursibBackend.Tests.Perf;

/// <summary>
/// A benchmark, not a check: skipped unless RUN_PERF=1, so the default test run (and CI) stays
/// fast and never fails on a slow machine. See docs/experiments/stage5-load-and-resilience.md.
/// </summary>
public sealed class PerfFactAttribute : FactAttribute
{
    public PerfFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RUN_PERF") != "1")
            Skip = "Benchmark: set RUN_PERF=1 (and build with -c Release) to run it.";
    }
}

/// <summary>Order statistics of a series of durations (milliseconds). Percentiles are nearest-rank, no smoothing.</summary>
internal readonly record struct Stats(double Mean, double P95, double P99, double Max)
{
    public static Stats Of(IReadOnlyCollection<double> values)
    {
        var s = values.Order().ToArray();
        double Rank(double p) => s[Math.Clamp((int)Math.Ceiling(p * s.Length) - 1, 0, s.Length - 1)];
        return new Stats(s.Average(), Rank(0.95), Rank(0.99), s[^1]);
    }

    public override string ToString() => FormattableString.Invariant($"{Mean:F4},{P95:F4},{P99:F4},{Max:F4}");

    public static string Header(string prefix) => $"{prefix}_mean_ms,{prefix}_p95_ms,{prefix}_p99_ms,{prefix}_max_ms";
}

/// <summary>Appends CSV rows to PERF_OUT/{name}.csv (default: the temp folder) and echoes them to the console.</summary>
internal static class PerfReport
{
    public static void Append(string name, string header, string row)
    {
        var dir = Environment.GetEnvironmentVariable("PERF_OUT") is { Length: > 0 } d ? d : Path.GetTempPath();
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name + ".csv");
        if (!File.Exists(path)) File.WriteAllText(path, "run," + header + "\n");
        var run = Environment.GetEnvironmentVariable("PERF_RUN") ?? "1";
        File.AppendAllText(path, $"{run},{row}\n");
        Console.WriteLine($"[{name}] {row}");
    }
}
