using System.Text.Json.Serialization;
using TursibBackend.Services.Observability;
using TursibBackend.Services.Twin;

namespace TursibBackend.Services.Events;

public static class EventPipelineExtensions
{
    /// <summary>
    /// Registers the Kafka consumer, SignalR broadcaster and history writer, and — unless the
    /// twin is disabled — the digital-twin service (stage 3D: <see cref="TwinQueue"/> +
    /// <see cref="TwinService"/>). Returns false (and registers nothing) when Kafka:BootstrapServers
    /// is empty, so production on Render keeps running on Firebase.
    /// <see cref="NetworkState"/> is registered separately in Program.cs (always), so the twin's
    /// read endpoints return empty instead of failing when the pipeline is off.
    /// </summary>
    public static bool AddEventPipeline(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(EventPipelineOptions.Section);
        var options = section.Get<EventPipelineOptions>() ?? new EventPipelineOptions();
        if (!options.Enabled)
            return false;

        services.Configure<EventPipelineOptions>(section);
        services.AddSignalR().AddJsonProtocol(o =>
            o.PayloadSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);

        services.AddSingleton(new HistorySampler(TimeSpan.FromSeconds(options.HistorySampleSeconds)));
        services.AddSingleton<HistoryQueue>();
        services.AddHostedService<VehiclePositionConsumer>();
        services.AddHostedService<LiveBroadcastService>();
        services.AddHostedService<HistoryWriter>();
        services.AddConsumerHealth();

        // Digital twin (stage 3D): on when Kafka is on and Twin:Enabled (default true).
        var twinSection = configuration.GetSection(TwinOptions.Section);
        var twinOptions = twinSection.Get<TwinOptions>() ?? new TwinOptions();
        if (twinOptions.Enabled)
        {
            services.Configure<TwinOptions>(twinSection);
            services.AddSingleton<TwinQueue>();
            services.AddSingleton<BunchingRecorder>();
            services.AddHostedService<BunchingReconciliationService>();   // before the twin: closes rows a previous run left open
            services.AddHostedService<TwinService>();
        }
        return true;
    }
}
