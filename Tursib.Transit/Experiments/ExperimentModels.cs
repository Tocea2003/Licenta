namespace Tursib.Transit.Experiments;

/// <summary>
/// Mean paired difference (policy minus baseline, seed by seed) of each metric with its 95% CI.
/// Pairing is valid because every seed gives both runs the same random draws (common random numbers).
/// </summary>
public sealed record PairedDifference(
    string Baseline,
    MeanCi HeadwayCv,
    MeanCi MeanWaitSec,
    MeanCi ExcessWaitSec,
    MeanCi BunchingEpisodes,
    MeanCi MeanHoldSec,
    MeanCi MeanTripTimeSec,
    MeanCi HeadwayDeviation);

/// <summary>Results of one policy over all seeds: per-seed metrics, mean ± 95% CI of each, and the paired difference to the first policy.</summary>
public sealed record PolicySummary(
    string Policy,
    int Seeds,
    MeanCi HeadwayCv,
    MeanCi MeanWaitSec,
    MeanCi ExcessWaitSec,
    MeanCi BunchingEpisodes,
    MeanCi MeanHoldSec,
    MeanCi MeanTripTimeSec,
    MeanCi HeadwayDeviation,
    IReadOnlyList<ExperimentMetrics> PerSeed,
    PairedDifference? PairedVsFirst);
