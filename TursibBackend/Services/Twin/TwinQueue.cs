using System.Threading.Channels;
using Tursib.Contracts;
using TursibBackend.Services.Observability;

namespace TursibBackend.Services.Twin;

/// <summary>
/// Hand-off between the Kafka consumer and the single <see cref="TwinService"/> reader.
/// Bounded so a slow twin drops the oldest positions instead of growing memory — same
/// pattern as <see cref="Events.HistoryQueue"/>.
/// </summary>
public sealed class TwinQueue(TursibMetrics? metrics = null)
{
    public const int Capacity = 20_000;

    private readonly Channel<VehiclePosition> channel = Channel.CreateBounded<VehiclePosition>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
        _ => metrics?.TwinQueueDropped());

    public ChannelReader<VehiclePosition> Reader => channel.Reader;

    public bool TryEnqueue(VehiclePosition position) => channel.Writer.TryWrite(position);
}
