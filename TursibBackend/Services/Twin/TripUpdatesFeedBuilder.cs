using System.Globalization;
using TransitRealtime;
using Tursib.Transit.Network;

namespace TursibBackend.Services.Twin;

/// <summary>
/// Builds a GTFS-Realtime TripUpdates feed from the twin's matched vehicles: one
/// <see cref="TripUpdate"/> per matched vehicle, carrying the trip, the vehicle, the current
/// delay and one <see cref="TripUpdate.Types.StopTimeUpdate"/> for the next stop. Pure (no EF,
/// no IO): the caller passes the matched twins and the day's network.
/// </summary>
public static class TripUpdatesFeedBuilder
{
    public static FeedMessage Build(IEnumerable<VehicleTwin> twins, TransitNetwork? network, DateTimeOffset now)
    {
        var feed = new FeedMessage
        {
            Header = new FeedHeader
            {
                GtfsRealtimeVersion = "2.0",
                Incrementality = FeedHeader.Types.Incrementality.FullDataset,
                Timestamp = (ulong)now.ToUnixTimeSeconds()
            }
        };

        if (network is null)
            return feed;

        string Date(VehicleTwin twin) => (twin.ServiceDate ?? network.ServiceDate).ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        foreach (var twin in twins.Where(t => t.Match is not null).OrderBy(t => t.Match!.TripId, StringComparer.Ordinal))
            feed.Entity.Add(ToEntity(twin, Date(twin), now));

        return feed;
    }

    public static FeedEntity ToEntity(VehicleTwin twin, string startDate, DateTimeOffset now)
    {
        var match = twin.Match!;
        var update = new TripUpdate
        {
            Trip = new TripDescriptor
            {
                TripId = match.TripId,
                RouteId = match.RouteId.ToString(CultureInfo.InvariantCulture),
                DirectionId = (uint)Math.Max(0, match.DirectionId),
                StartDate = startDate,
                ScheduleRelationship = TripDescriptor.Types.ScheduleRelationship.Scheduled
            },
            Vehicle = new VehicleDescriptor { Id = twin.VehicleId },
            Delay = (int)Math.Round(match.DelaySec),
            Timestamp = (ulong)Math.Max(0, match.UnixTime)
        };

        update.StopTimeUpdate.Add(new TripUpdate.Types.StopTimeUpdate
        {
            StopSequence = (uint)match.NextStopIndex,
            StopId = match.NextStopId.ToString(CultureInfo.InvariantCulture),
            Arrival = new TripUpdate.Types.StopTimeEvent { Delay = (int)Math.Round(match.DelaySec) },
            ScheduleRelationship = TripUpdate.Types.StopTimeUpdate.Types.ScheduleRelationship.Scheduled
        });

        return new FeedEntity { Id = match.TripId, TripUpdate = update };
    }
}
