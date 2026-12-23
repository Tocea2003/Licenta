namespace Tursib.Transit.Validation;

/// <summary>Summary of a sample. All values are 0 when it is empty.</summary>
public sealed record Distribution(int Count, double Mean, double Sd, double P10, double P25, double P50, double P75, double P90)
{
    public static Distribution Of(IEnumerable<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var v = values.Order().ToArray();
        if (v.Length == 0) return new Distribution(0, 0, 0, 0, 0, 0, 0, 0);
        var mean = v.Average();
        var sd = Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / v.Length);
        return new Distribution(v.Length, mean, sd,
            Quantile(v, 0.10), Quantile(v, 0.25), Quantile(v, 0.50), Quantile(v, 0.75), Quantile(v, 0.90));
    }

    /// <summary>Quantile of an ascending array, interpolating between order statistics.</summary>
    public static double Quantile(IReadOnlyList<double> sorted, double q)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        if (sorted.Count == 0) return 0;
        var pos = Math.Clamp(q, 0, 1) * (sorted.Count - 1);
        var lo = (int)pos;
        var hi = Math.Min(lo + 1, sorted.Count - 1);
        return sorted[lo] + (pos - lo) * (sorted[hi] - sorted[lo]);
    }

    /// <summary>
    /// Kolmogorov–Smirnov distance: the largest gap between the two empirical distribution functions,
    /// 0 (same) to 1 (disjoint). Used as a size of the difference, not as a test: positions of one
    /// evening are not independent.
    /// </summary>
    public static double KsDistance(IEnumerable<double> a, IEnumerable<double> b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var x = a.Order().ToArray();
        var y = b.Order().ToArray();
        if (x.Length == 0 || y.Length == 0) return 0;
        int i = 0, j = 0;
        double max = 0;
        while (i < x.Length && j < y.Length)
        {
            var v = Math.Min(x[i], y[j]);
            while (i < x.Length && x[i] <= v) i++;
            while (j < y.Length && y[j] <= v) j++;
            max = Math.Max(max, Math.Abs((double)i / x.Length - (double)j / y.Length));
        }
        return max;
    }
}
