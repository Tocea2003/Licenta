using System.Diagnostics;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Tursib.Contracts;
using Tursib.Transit.Geometry;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Headways;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;
using TursibBackend.Hubs;
using TursibBackend.Services.Control;
using TursibBackend.Services.Events;
using TursibBackend.Services.Observability;

namespace TursibBackend.Services.Twin;

/// <summary>
/// The digital twin, running inside the backend. The single reader of <see cref="TwinQueue"/>:
/// it maps each live Kafka position to a scheduled GTFS trip with a shared <see cref="TripMatcher"/>,
/// keeps the result in <see cref="NetworkState"/>, and every <see cref="TwinOptions.EvaluateEverySec"/>
/// pushes the vehicles that changed to their route's SignalR group ("twin" message) and prunes stale
/// vehicles. Registered only when the event pipeline (Kafka) and the twin are both enabled, so
/// production (no Kafka) never runs it. Single-threaded, like the history writer, so the matcher
/// (which is not thread-safe) is only ever touched here.
/// </summary>
public sealed class TwinService : BackgroundService
{
    private static readonly TimeSpan PruneEvery = TimeSpan.FromSeconds(30);

    /// <summary>A trip change that puts the vehicle further back than this (beyond GPS noise) is a new run.</summary>
    private const double NewRunBackwardM = 150;

    private readonly TwinQueue _queue;
    private readonly NetworkState _state;
    private readonly TransitNetworkProvider _networks;
    private readonly ServiceClock _clock;
    private readonly IHubContext<VehiclesHub> _hub;
    private readonly TwinOptions _options;
    private readonly int _staleAfterSeconds;
    private readonly ILogger<TwinService> _logger;
    private readonly TursibMetrics _metrics;
    private readonly BunchingRecorder _recorder;
    private readonly ControlCoordinator? _control;   // null unless Control:Enabled
    private readonly BunchingDetector _bunching;
    private readonly MatcherOptions _matcherOptions = new();
    private readonly TripMatcher _matcher;
    private readonly Dictionary<string, Ring> _trajectories = new(StringComparer.Ordinal);

    public TwinService(
        TwinQueue queue,
        NetworkState state,
        TransitNetworkProvider networks,
        ServiceClock clock,
        IHubContext<VehiclesHub> hub,
        IOptions<TwinOptions> options,
        IOptions<EventPipelineOptions> pipeline,
        BunchingRecorder recorder,
        TursibMetrics metrics,
        ILogger<TwinService> logger,
        ControlCoordinator? control = null)
    {
        _control = control;
        _queue = queue;
        _state = state;
        _networks = networks;
        _clock = clock;
        _hub = hub;
        _options = options.Value;
        _staleAfterSeconds = pipeline.Value.StaleAfterSeconds;
        _recorder = recorder;
        _metrics = metrics;
        _bunching = new BunchingDetector(_options.ToBunchingOptions());
        _matcher = new TripMatcher(_matcherOptions);
        _logger = logger;
    }

    /// <summary>Per-vehicle trajectory sampler (owned by this single-threaded service).</summary>
    private sealed class Ring
    {
        public readonly List<TrajectorySample> Samples = [];
        public IReadOnlyList<TrajectorySample> Published = [];
        public long? LastSampleTs;          // null until the first sample
        public string? TripId;
        public string? PatternId;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, _options.EvaluateEverySec)));
        var lastPrune = DateTimeOffset.UtcNow;
        var lastBunching = DateTimeOffset.MinValue;
        _logger.LogInformation("Digital twin started (evaluate every {Sec}s, clock offset {Offset} min)",
            _options.EvaluateEverySec, _options.ClockOffsetMinutes);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var started = Stopwatch.GetTimestamp();
            try
            {
                var (today, sec) = _clock.At(DateTimeOffset.UtcNow);
                var network = await _networks.GetAsync(today, stoppingToken);
                var previous = sec < ServiceDayResolver.LateHorizonSec
                    ? await _networks.GetAsync(today.AddDays(-1), stoppingToken)
                    : null;
                _state.SetNetwork(network, previous);

                // Drain everything queued since the last tick and match it against today's network.
                while (_queue.Reader.TryRead(out var position))
                    Process(position, network);

                await BroadcastChangedAsync(stoppingToken);

                var now = DateTimeOffset.UtcNow;
                if (_control is not null)
                    await _control.EvaluateAsync(network,
                        _state.Snapshot().Where(t => t.ServiceDate == network?.ServiceDate).ToList(), now, stoppingToken);

                if (network is not null && (now - lastBunching).TotalSeconds >= _options.BunchingEvaluateEverySec - 0.5)
                {
                    lastBunching = now;
                    await EvaluateBunchingAsync(network, now, stoppingToken);
                }

                if (now - lastPrune >= PruneEvery)
                {
                    lastPrune = now;
                    PruneStale(now, stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Twin evaluation failed");
            }
            finally
            {
                _metrics.TwinEvaluated(Stopwatch.GetElapsedTime(started));
            }
        }
    }

    /// <summary>
    /// Graceful shutdown: once the evaluation loop has ended, closes the episodes still open (in the
    /// detector and so in the database) instead of leaving them open forever. Best effort, bounded.
    /// </summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            var closed = _bunching.CloseAll(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            foreach (var episode in closed)
                await _recorder.SaveAsync(episode, cts.Token);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Closing open bunching episodes on shutdown failed");
        }
    }

    private void Process(VehiclePosition position, TransitNetwork? network)
    {
        if (network is null)
            return;

        // The ingestion validator already rejects these. One stored NaN would make every REST answer
        // that lists the vehicle fail, because JSON cannot represent it.
        if (!double.IsFinite(position.Latitude) || !double.IsFinite(position.Longitude)
            || !double.IsFinite(position.Speed) || !double.IsFinite(position.Heading))
            return;

        var (date, serviceSec) = _clock.At(position.Timestamp);
        // A position whose own service day differs from the loaded one (e.g. around midnight)
        // is matched against the day it actually belongs to, if that network is cached.
        var net = date == network.ServiceDate ? network : _networks.GetAsync(date).GetAwaiter().GetResult();
        if (net is null)
            return;

        if (serviceSec < ServiceDayResolver.LateHorizonSec
            && _networks.GetAsync(date.AddDays(-1)).GetAwaiter().GetResult() is { } yesterday
            && ServiceDayResolver.BelongsToPreviousDay(net, yesterday, position.RouteId, serviceSec, _matcherOptions))
        {
            net = yesterday;
            serviceSec += 86_400;
        }

        _metrics.PositionEvaluated(position.Timestamp);
        var obs = new VehicleObservation(
            position.VehicleId,
            position.RouteId,
            position.DirectionId,
            position.TripId,
            new GeoPoint(position.Latitude, position.Longitude),
            position.Speed > 0 ? position.Heading : null,
            position.Speed,
            position.Timestamp);

        var match = _matcher.Update(obs, net, serviceSec);

        var trajectory = SampleTrajectory(position, match);
        _state.Update(new VehicleTwin(position, match, trajectory, net.ServiceDate));
    }

    private IReadOnlyList<TrajectorySample> SampleTrajectory(VehiclePosition position, TripMatch? match)
    {
        if (match is null)
            return [];

        if (!_trajectories.TryGetValue(position.VehicleId, out var ring))
            _trajectories[position.VehicleId] = ring = new Ring();

        // Distances belong to one run along one pattern: the next trip starts a new trajectory, or the
        // leader's pass of an earlier trip would be taken for its latest one. When the matcher only
        // corrects the trip of a bus that keeps moving forward on the same pattern, the history stays.
        if (ring.TripId != match.TripId)
        {
            if (ring.PatternId != match.PatternId
                || (ring.Samples.Count > 0 && match.DistanceAlongM < ring.Samples[^1].DistanceAlongM - NewRunBackwardM))
            {
                ring.Samples.Clear();
                ring.Published = [];
                ring.LastSampleTs = null;
            }
            ring.TripId = match.TripId;
            ring.PatternId = match.PatternId;
        }

        if (ring.LastSampleTs is not { } last || position.Timestamp - last >= Math.Max(1, _options.TrajectorySampleSeconds))
        {
            ring.Samples.Add(new TrajectorySample(position.Timestamp, match.DistanceAlongM));
            ring.LastSampleTs = position.Timestamp;

            var cutoff = position.Timestamp - _options.TrajectoryMinutes * 60L;
            ring.Samples.RemoveAll(s => s.UnixTime < cutoff);
            ring.Published = ring.Samples.ToArray();
        }
        return ring.Published;
    }

    private async Task BroadcastChangedAsync(CancellationToken ct)
    {
        var changed = _state.DrainChanged();
        if (changed.Count == 0)
            return;

        foreach (var group in changed.GroupBy(t => t.RouteId))
        {
            var payload = group.Select(TwinVehicleDto.From).ToList();
            await _hub.Clients.Group(VehiclesHub.RouteGroup(group.Key)).SendAsync(VehiclesHub.TwinMessage, payload, ct);
            _metrics.TwinMessageSent();
        }
    }

    /// <summary>
    /// Headways of every route/direction, then bunching episodes opened or closed by this evaluation:
    /// each is persisted (a database error is logged, never thrown) and pushed to the route's SignalR
    /// group as a "bunching" message.
    /// </summary>
    private async Task EvaluateBunchingAsync(TransitNetwork network, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            var unix = now.ToUnixTimeSeconds();
            var samples = HeadwayEvaluator.Compute(_state.Snapshot(), network, unix, _options.HeadwayMaxAgeSec);
            if (_state.PreviousNetwork is { } previous) // the last buses of yesterday pair among themselves
                samples = [.. samples, .. HeadwayEvaluator.Compute(_state.Snapshot(), previous, unix, _options.HeadwayMaxAgeSec)];
            var episodes = _bunching.Evaluate(samples, unix);
            _metrics.SetOpenEpisodes(_bunching.OpenCount);

            foreach (var episode in episodes)
            {
                _metrics.EpisodeChanged(closed: episode.EndedAt is not null);
                await _recorder.SaveAsync(episode, ct);
                try
                {
                    await _hub.Clients.Group(VehiclesHub.RouteGroup(episode.RouteId))
                        .SendAsync(VehiclesHub.BunchingMessage, episode.ToMessage(), ct);
                    _metrics.BunchingMessageSent();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Pushing bunching episode {Id} failed", episode.Id);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Bunching evaluation failed");
        }
    }

    private void PruneStale(DateTimeOffset now, CancellationToken ct)
    {
        var removed = _state.Prune(now, TimeSpan.FromSeconds(_staleAfterSeconds));
        foreach (var id in removed)
        {
            _matcher.Forget(id);
            _trajectories.Remove(id);
        }
    }
}
