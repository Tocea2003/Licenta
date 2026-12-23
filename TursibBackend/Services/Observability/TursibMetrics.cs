using System.Diagnostics.Metrics;
using Tursib.Transit.Control;
using TursibBackend.Services.Twin;

namespace TursibBackend.Services.Observability;

/// <summary>
/// Instruments of the event pipeline and the digital twin (ADR-011), on the <c>Tursib</c> meter.
/// Always registered. Totals and gauges are observable instruments over fields of this object, so
/// they are exposed as 0 from the first scrape even when the pipeline is off; the two histograms
/// appear after their first measurement. The only labels are the fixed sets below: /metrics is
/// public, so never add vehicle ids, user names, IPs or URLs.
/// </summary>
public sealed class TursibMetrics
{
    public const string MeterName = "Tursib";

    private readonly Histogram<double> _evaluationDuration;
    private readonly Histogram<double> _positionAge;

    private long _positionsConsumed;
    private long _twinQueueDropped;
    private long _historyRowsWritten;
    private long _positionsMessages;
    private long _twinMessages;
    private long _bunchingMessages;
    private long _controlMessages;
    private long _commandsSent;
    private long _commandsApplied;
    private long _commandsExpired;
    private long _episodesOpened;
    private long _episodesClosed;
    private int _episodesOpen;

    public TursibMetrics(IMeterFactory meters, NetworkState twins)
    {
        var meter = meters.Create(MeterName);

        meter.CreateObservableCounter("tursib.positions.consumed", () => Interlocked.Read(ref _positionsConsumed),
            "{position}", "Valid positions read from Kafka.");
        meter.CreateObservableCounter("tursib.twin.queue.dropped", () => Interlocked.Read(ref _twinQueueDropped),
            "{position}", "Positions discarded because the twin queue was full.");
        meter.CreateObservableCounter("tursib.history.rows.written", () => Interlocked.Read(ref _historyRowsWritten),
            "{row}", "Position history rows saved to the database.");
        meter.CreateObservableCounter("tursib.signalr.messages", SignalRMessages,
            "{message}", "SignalR sends by message type (one per broadcast, whatever the number of clients).");
        meter.CreateObservableCounter("tursib.bunching.episodes.opened", () => Interlocked.Read(ref _episodesOpened),
            "{episode}", "Bunching episodes opened.");
        meter.CreateObservableCounter("tursib.bunching.episodes.closed", () => Interlocked.Read(ref _episodesClosed),
            "{episode}", "Bunching episodes closed.");
        meter.CreateObservableGauge("tursib.bunching.episodes.open", () => Volatile.Read(ref _episodesOpen),
            "{episode}", "Bunching episodes open now.");
        meter.CreateObservableCounter("tursib.control.commands", ControlCommands,
            "{command}", "Holding commands by the state they reached (sent, then applied or expired).");
        meter.CreateObservableGauge("tursib.twin.vehicles", () => TwinVehicles(twins),
            "{vehicle}", "Vehicles in the twin, matched or not to a scheduled trip.");

        _evaluationDuration = meter.CreateHistogram("tursib.twin.evaluation.duration", "s",
            "Duration of one twin evaluation tick.", tags: null, new InstrumentAdvice<double>
            {
                HistogramBucketBoundaries = [0.001, 0.0025, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10]
            });
        _positionAge = meter.CreateHistogram("tursib.twin.position.age", "s",
            "Age of a position when the twin evaluates it (timestamps have 1 s resolution).", tags: null,
            new InstrumentAdvice<double>
            {
                HistogramBucketBoundaries = [1, 2, 3, 4, 5, 7.5, 10, 15, 30, 60, 120, 300]
            });
    }

    public void PositionConsumed() => Interlocked.Increment(ref _positionsConsumed);

    public void TwinQueueDropped() => Interlocked.Increment(ref _twinQueueDropped);

    public void HistoryRowsWritten(int rows) => Interlocked.Add(ref _historyRowsWritten, rows);

    public void PositionsMessageSent() => Interlocked.Increment(ref _positionsMessages);

    public void TwinMessageSent() => Interlocked.Increment(ref _twinMessages);

    public void BunchingMessageSent() => Interlocked.Increment(ref _bunchingMessages);

    public void ControlMessageSent() => Interlocked.Increment(ref _controlMessages);

    public void ControlCommand(AdviceState state)
    {
        switch (state)
        {
            case AdviceState.Sent: Interlocked.Increment(ref _commandsSent); break;
            case AdviceState.Applied: Interlocked.Increment(ref _commandsApplied); break;
            default: Interlocked.Increment(ref _commandsExpired); break;
        }
    }

    public void EpisodeChanged(bool closed) => Interlocked.Increment(ref closed ? ref _episodesClosed : ref _episodesOpened);

    public void SetOpenEpisodes(int count) => Volatile.Write(ref _episodesOpen, count);

    public void TwinEvaluated(TimeSpan duration) => _evaluationDuration.Record(duration.TotalSeconds);

    /// <summary>
    /// Records now − <paramref name="unixTime"/>. The timestamp is truncated to a whole second, so
    /// the age is overestimated by up to 1 s; a device clock running ahead counts as 0.
    /// </summary>
    public void PositionEvaluated(long unixTime) =>
        _positionAge.Record(Math.Max(0, (DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(unixTime)).TotalSeconds));

    private Measurement<long>[] SignalRMessages() =>
    [
        new(Interlocked.Read(ref _positionsMessages), new KeyValuePair<string, object?>("type", "positions")),
        new(Interlocked.Read(ref _twinMessages), new KeyValuePair<string, object?>("type", "twin")),
        new(Interlocked.Read(ref _bunchingMessages), new KeyValuePair<string, object?>("type", "bunching")),
        new(Interlocked.Read(ref _controlMessages), new KeyValuePair<string, object?>("type", "control"))
    ];

    private Measurement<long>[] ControlCommands() =>
    [
        new(Interlocked.Read(ref _commandsSent), new KeyValuePair<string, object?>("state", "sent")),
        new(Interlocked.Read(ref _commandsApplied), new KeyValuePair<string, object?>("state", "applied")),
        new(Interlocked.Read(ref _commandsExpired), new KeyValuePair<string, object?>("state", "expired"))
    ];

    private static Measurement<int>[] TwinVehicles(NetworkState twins)
    {
        var snapshot = twins.Snapshot();
        var matched = snapshot.Count(t => t.Match is not null);
        return
        [
            new(matched, new KeyValuePair<string, object?>("state", "matched")),
            new(snapshot.Count - matched, new KeyValuePair<string, object?>("state", "unmatched"))
        ];
    }
}
