using Tursib.Transit.Headways;
using TursibBackend.Models;

namespace TursibBackend.Services.Twin;

/// <summary>One headway between a leader and the vehicle behind it (GET /api/twin/routes/{id}/headways).</summary>
public sealed record HeadwaySampleDto(
    string LeaderVehicleId,
    string FollowerVehicleId,
    string LeaderTripId,
    string FollowerTripId,
    double DistanceHeadwayM,
    double? TimeHeadwaySec,
    double ScheduledHeadwaySec,
    double? Ratio,
    string Severity);

public sealed record HeadwayStatsDto(int Count, double? MeanHeadwaySec, double? Cv, double? MeanWaitSec);

public sealed record RouteHeadwaysDto(
    int RouteId,
    int? DirectionId,
    long AsOf,
    IReadOnlyList<HeadwaySampleDto> Samples,
    HeadwayStatsDto Stats)
{
    public static RouteHeadwaysDto Empty(int routeId, int? directionId, long asOf) =>
        new(routeId, directionId, asOf, [], new HeadwayStatsDto(0, null, null, null));

    public static RouteHeadwaysDto From(int routeId, int? directionId, long asOf, IReadOnlyList<HeadwaySample> samples, BunchingOptions options)
    {
        var dtos = samples
            .Select(s => new HeadwaySampleDto(
                s.LeaderVehicleId, s.FollowerVehicleId, s.LeaderTripId, s.FollowerTripId,
                Math.Round(s.DistanceHeadwayM, 1),
                s.TimeHeadwaySec is double t ? Math.Round(t, 1) : null,
                Math.Round(s.ScheduledHeadwaySec, 1),
                s.Ratio is double r ? Math.Round(r, 3) : null,
                BunchingDtoExtensions.SeverityName(BunchingDetector.Classify(s, options))))
            .ToList();

        var times = samples.Where(s => s.TimeHeadwaySec.HasValue).Select(s => s.TimeHeadwaySec!.Value).ToList();
        var stats = times.Count == 0
            ? new HeadwayStatsDto(samples.Count, null, null, null)
            : new HeadwayStatsDto(samples.Count, Math.Round(times.Average(), 1),
                times.Count < 2 ? null : Math.Round(HeadwayStats.Cv(times), 3), // one headway says nothing about regularity
                Math.Round(HeadwayStats.MeanWaitSec(times), 1));
        return new RouteHeadwaysDto(routeId, directionId, asOf, dtos, stats);
    }
}

/// <summary>A persisted bunching episode (GET /api/bunching/events).</summary>
public sealed record BunchingEventDto(
    Guid Id,
    int RouteId,
    int DirectionId,
    string LeaderVehicleId,
    string FollowerVehicleId,
    long StartedAt,
    long? EndedAt,
    double MinRatio,
    double MinDistanceM,
    string MaxSeverity);

/// <summary>The SignalR "bunching" message: an episode that opened or closed (<paramref name="Closed"/>).</summary>
public sealed record BunchingMessageDto(
    Guid Id,
    int RouteId,
    int DirectionId,
    string LeaderVehicleId,
    string FollowerVehicleId,
    long StartedAt,
    long? EndedAt,
    double MinRatio,
    double MinDistanceM,
    string MaxSeverity,
    bool Closed);

/// <summary>One row of GET /api/bunching/summary.</summary>
public sealed record BunchingSummaryDto(int RouteId, int Episodes, int OpenEpisodes);

public static class BunchingDtoExtensions
{
    public static string SeverityName(BunchingSeverity severity) => severity.ToString().ToLowerInvariant();

    public static BunchingMessageDto ToMessage(this BunchingEpisode e) => new(
        e.Id, e.RouteId, e.DirectionId, e.LeaderVehicleId, e.FollowerVehicleId,
        e.StartedAt, e.EndedAt, Math.Round(e.MinRatio, 3), Math.Round(e.MinDistanceM, 1),
        SeverityName(e.MaxSeverity), Closed: e.EndedAt is not null);

    public static BunchingEventDto ToDto(this BunchingEvent e) => new(
        e.Id, e.RouteId, e.DirectionId, e.LeaderVehicleId, e.FollowerVehicleId,
        ToUnix(e.StartedAt), e.EndedAt is DateTime end ? ToUnix(end) : null,
        Math.Round(e.MinRatio, 3), Math.Round(e.MinDistanceM, 1), e.MaxSeverity);

    public static BunchingEvent ToEntity(this BunchingEpisode e) => new()
    {
        Id = e.Id,
        RouteId = e.RouteId,
        DirectionId = e.DirectionId,
        LeaderVehicleId = e.LeaderVehicleId,
        FollowerVehicleId = e.FollowerVehicleId,
        StartedAt = FromUnix(e.StartedAt),
        EndedAt = e.EndedAt is long end ? FromUnix(end) : null,
        MinRatio = e.MinRatio,
        MinDistanceM = e.MinDistanceM,
        MaxSeverity = SeverityName(e.MaxSeverity)
    };

    public static long ToUnix(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds();

    public static DateTime FromUnix(long unix) => DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;
}
