using System.Threading.Channels;
using Tursib.Contracts;

namespace TursibBackend.Services.Twin;

/// <summary>
/// Hand-off between the Kafka consumer and the single <see cref="TwinService"/> reader.
/// Bounded so a slow twin drops the oldest positions instead of growing memory — same
/// pattern as <see cref="Events.HistoryQueue"/>.
/// </summary>
public sealed class TwinQueue
{
    private readonly Channel<VehiclePosition> channel = Channel.CreateBounded<VehiclePosition>(
        new BoundedChannelOptions(20_000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public ChannelReader<VehiclePosition> Reader => channel.Reader;

    public bool TryEnqueue(VehiclePosition position) => channel.Writer.TryWrite(position);
}
