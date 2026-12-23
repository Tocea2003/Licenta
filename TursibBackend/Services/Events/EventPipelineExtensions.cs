using System.Text.Json.Serialization;
using TursibBackend.Services.Control;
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
            services.AddLiveControl(configuration);                       // before the twin, which drives it
            services.AddHostedService<TwinService>();
        }
        return true;
    }

    /// <summary>
    /// The holding loop of stage 4C: only with Control:Enabled (default false). Its parameters are
    /// checked here, so a wrong policy name stops the start-up.
    /// </summary>
    private static void AddLiveControl(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ControlOptions.Section);
        var options = section.Get<ControlOptions>() ?? new ControlOptions();
        if (!options.Enabled)
            return;
        options.CreatePolicy();

        services.Configure<ControlOptions>(section);
        services.AddSingleton<ControlMqttGateway>();
        services.AddSingleton<IHoldCommandPublisher>(sp => sp.GetRequiredService<ControlMqttGateway>());
        services.AddHostedService(sp => sp.GetRequiredService<ControlMqttGateway>());
        services.AddSingleton<ControlCoordinator>();
    }
}
