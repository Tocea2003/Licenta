namespace Tursib.Transit.Experiments;

/// <summary>A sample mean with the half-width of its 95% confidence interval.</summary>
public readonly record struct MeanCi(double Mean, double HalfWidth95)
{
    public double Low => Mean - HalfWidth95;

    public double High => Mean + HalfWidth95;

    // Two-sided 95% Student-t quantiles t(0.975, df) for df = 1..29.
    private static readonly double[] T975 =
    [
        12.706, 4.303, 3.182, 2.776, 2.571, 2.447, 2.365, 2.306, 2.262, 2.228,
        2.201, 2.179, 2.160, 2.145, 2.131, 2.120, 2.110, 2.101, 2.093, 2.086,
        2.080, 2.074, 2.069, 2.064, 2.060, 2.056, 2.052, 2.048, 2.045,
    ];

    /// <summary>
    /// Mean and 95% CI half-width of <paramref name="values"/>: Student-t quantile for fewer
    /// than 30 samples, the normal quantile (1.96) from 30 on. One sample has no interval.
    /// </summary>
    public static MeanCi FromSamples(IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var n = values.Count;
        if (n == 0) return new MeanCi(double.NaN, double.NaN);
        var mean = values.Average();
        if (n == 1) return new MeanCi(mean, double.NaN);

        var variance = values.Sum(v => (v - mean) * (v - mean)) / (n - 1);
        var standardError = Math.Sqrt(variance / n);
        var quantile = n >= 30 ? 1.96 : T975[n - 2];
        return new MeanCi(mean, quantile * standardError);
    }
}
