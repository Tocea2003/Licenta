namespace Tursib.Transit.Headways;

/// <summary>Summary statistics of a set of headways (seconds).</summary>
public static class HeadwayStats
{
    /// <summary>Coefficient of variation (population standard deviation / mean); 0 for fewer than two values or a zero mean.</summary>
    public static double Cv(IReadOnlyList<double> headways)
    {
        ArgumentNullException.ThrowIfNull(headways);
        if (headways.Count < 2) return 0;
        var mean = headways.Average();
        if (mean <= 0) return 0;
        var variance = headways.Sum(h => (h - mean) * (h - mean)) / headways.Count;
        return Math.Sqrt(variance) / mean;
    }

    /// <summary>
    /// Expected waiting time of a passenger arriving at random: E[H²] / (2 E[H]) = (E[H]/2)(1 + CV²).
    /// Even headways give H/2; irregular ones wait longer, which is the passenger cost of bunching.
    /// </summary>
    public static double MeanWaitSec(IReadOnlyList<double> headways)
    {
        ArgumentNullException.ThrowIfNull(headways);
        if (headways.Count == 0) return 0;
        var mean = headways.Average();
        if (mean <= 0) return 0;
        return headways.Sum(h => h * h) / headways.Count / (2 * mean);
    }
}
