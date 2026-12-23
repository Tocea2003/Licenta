using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Tursib.Contracts;
using Tursib.Transit.Control;
using Tursib.Transit.Gtfs;
using Tursib.Transit.Network;
using TursibBackend.Hubs;
using TursibBackend.Services.Observability;
using TursibBackend.Services.Twin;

namespace TursibBackend.Services.Control;

/// <summary>Sends a holding command to its vehicle.</summary>
public interface IHoldCommandPublisher
{
    Task PublishAsync(HoldCommand command, CancellationToken ct);
}

/// <summary>
/// The backend side of the live control loop (stage 4C, ADR-013), driven by
/// <see cref="TwinService"/> once per tick: decides with <see cref="LiveHoldingAdvisor"/> on the
/// twin's vehicles and headways, sends the commands, expires the unanswered ones and pushes every
/// change to the route's SignalR group ("control" message). Registered only when the pipeline, the
/// twin and Control:Enabled are all on.
/// </summary>
public sealed class ControlCoordinator
{
    /// <summary>Extra wait after a command's expiry, for an answer still on its way.</summary>
    private const int AckGraceSec = 10;

    private readonly ControlState _state;
    private readonly IHoldCommandPublisher _publisher;
    private readonly ServiceClock _clock;
    private readonly IHubContext<VehiclesHub> _hub;
    private readonly ControlOptions _options;
    private readonly TwinOptions _twin;
    private readonly IHoldingPolicy _policy;
    private readonly TursibMetrics _metrics;
    private readonly ILogger<ControlCoordinator> _logger;

    private TransitNetwork? _network;
    private IControlStopSelector? _controlStops;

    public ControlCoordinator(
        ControlState state,
        IHoldCommandPublisher publisher,
        ServiceClock clock,
        IHubContext<VehiclesHub> hub,
        IOptions<ControlOptions> options,
        IOptions<TwinOptions> twin,
        TursibMetrics metrics,
        ILogger<ControlCoordinator> logger)
    {
        _state = state;
        _publisher = publisher;
        _clock = clock;
        _hub = hub;
        _options = options.Value;
        _twin = twin.Value;
        _policy = _options.CreatePolicy();
        _metrics = metrics;
        _logger = logger;
        _state.Activate(_policy.Name);
        logger.LogInformation("Live holding control on: {Policy}", _policy.Name);
    }

    /// <summary>
    /// One control step. Never throws (except on cancellation): control must not stop the twin.
    /// </summary>
    public async Task EvaluateAsync(TransitNetwork? network, IReadOnlyList<VehicleTwin> twins,
        DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            var unix = now.ToUnixTimeSeconds();
            if (network is not null)
                await DecideAsync(network, twins, now, ct);

            foreach (var expired in _state.Change(book => book.ExpireOverdue(unix, AckGraceSec)))
                _metrics.ControlCommand(expired.State);

            foreach (var advice in _state.DrainChanged())
            {
                await _hub.Clients.Group(VehiclesHub.RouteGroup(advice.Decision.RouteId))
                    .SendAsync(VehiclesHub.ControlMessage, HoldAdviceDto.From(advice), ct);
                _metrics.ControlMessageSent();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Control evaluation failed");
        }
    }

    private async Task DecideAsync(TransitNetwork network, IReadOnlyList<VehicleTwin> twins,
        DateTimeOffset now, CancellationToken ct)
    {
        var unix = now.ToUnixTimeSeconds();
        if (!ReferenceEquals(network, _network))
        {
            _network = network;
            _controlStops = _options.AllStops ? null : new DefaultControlStopSelector(network);
        }

        var matches = twins
            .Where(t => t.Match is not null && unix - t.UnixTime <= _twin.HeadwayMaxAgeSec)
            .Select(t => t.Match!)
            .ToList();
        var headways = HeadwayEvaluator.Compute(twins, network, unix, _twin.HeadwayMaxAgeSec);
        var serviceSec = _clock.At(now).Sec;

        var issued = _state.Change(book =>
        {
            var decisions = LiveHoldingAdvisor.Decide(
                network, matches, headways, _policy, _controlStops, _options.ToHoldingOptions(), serviceSec,
                (vehicle, trip, stop) => book.IsDecided(vehicle, trip, stop, unix),
                book.AdvisedHoldSec);
            return decisions
                .Select(d => book.Record(d, _policy.Name, Guid.NewGuid().ToString("N"), unix, _options.CommandTtlSec))
                .ToList();
        });

        foreach (var advice in issued)
        {
            var d = advice.Decision;
            try
            {
                await _publisher.PublishAsync(new HoldCommand
                {
                    CommandId = advice.Id,
                    VehicleId = d.VehicleId,
                    RouteId = d.RouteId,
                    TripId = d.TripId,
                    StopId = d.StopId,
                    HoldSeconds = d.HoldSec,
                    IssuedAt = advice.IssuedAt,
                    ExpiresAt = advice.ExpiresAt,
                    Policy = advice.Policy
                }, ct);
                _metrics.ControlCommand(AdviceState.Sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Sending holding command {Id} failed", advice.Id);
                foreach (var failed in _state.Change(book => [book.Fail(advice.Id, unix)]))
                    _metrics.ControlCommand(failed.State);
            }
        }
    }
}
