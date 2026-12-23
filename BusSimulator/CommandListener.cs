using System.Collections.Concurrent;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Extensions.ManagedClient;
using MQTTnet.Protocol;
using MQTTnet.Server;
using Tursib.Contracts;
using Tursib.Transit.Control;

namespace BusSimulator
{
    /// <summary>
    /// The on-board side of the live control loop (stage 4C): receives holding commands over MQTT,
    /// hands them to the <see cref="HoldCommandExecutor"/> on the simulation's own thread (the
    /// engine is not thread-safe) and answers each with applied or rejected. Used in schedule mode
    /// when PUBLISH_TARGETS includes mqtt; SIM_ACCEPT_COMMANDS=false turns it off.
    /// </summary>
    sealed class CommandListener : IAsyncDisposable
    {
        private readonly IManagedMqttClient client = new MqttFactory().CreateManagedMqttClient();
        private readonly ConcurrentQueue<HoldCommand> received = new();

        public static async Task<CommandListener?> FromEnvironmentAsync()
        {
            var targets = Environment.GetEnvironmentVariable("PUBLISH_TARGETS") ?? "";
            var accept = Environment.GetEnvironmentVariable("SIM_ACCEPT_COMMANDS")?.Trim().ToLowerInvariant();
            if (!targets.Contains("mqtt", StringComparison.OrdinalIgnoreCase) || accept is "0" or "false" or "no" or "off")
                return null;

            var host = Environment.GetEnvironmentVariable("MQTT_HOST") ?? "localhost";
            var port = int.TryParse(Environment.GetEnvironmentVariable("MQTT_PORT"), out var p) ? p : 1883;
            var listener = await ConnectAsync(host, port);
            Console.WriteLine($"🎛️  Accepting holding commands on {Topics.MqttCommandFilter}");
            return listener;
        }

        /// <summary>Connects (and reconnects) in the background.</summary>
        public static async Task<CommandListener> ConnectAsync(string host, int port)
        {
            var listener = new CommandListener();
            await listener.StartAsync(host, port);
            return listener;
        }

        private async Task StartAsync(string host, int port)
        {
            client.ApplicationMessageReceivedAsync += e =>
            {
                var message = e.ApplicationMessage;
                if (Topics.FromMqttCommandTopic(message.Topic) is { } from
                    && ContractJson.TryDeserializeCommand(message.PayloadSegment) is { } command
                    && command.VehicleId == from.VehicleId && command.RouteId == from.RouteId)
                    received.Enqueue(command);
                return Task.CompletedTask;
            };

            await client.SubscribeAsync(Topics.MqttCommandFilter, MqttQualityOfServiceLevel.AtLeastOnce);
            await client.StartAsync(new ManagedMqttClientOptionsBuilder()
                .WithAutoReconnectDelay(TimeSpan.FromSeconds(5))
                .WithMaxPendingMessages(500)
                .WithPendingMessagesOverflowStrategy(MqttPendingMessagesOverflowStrategy.DropOldestQueuedMessage)
                .WithClientOptions(new MqttClientOptionsBuilder()
                    .WithTcpServer(host, port)
                    .WithClientId($"tursib-sim-commands-{Guid.NewGuid():N}")
                    .WithCleanSession()
                    .Build())
                .Build());
        }

        /// <summary>Takes the queued commands, advances the simulation and sends the answers.</summary>
        public async Task PumpAsync(HoldCommandExecutor executor, IReadOnlyList<int> routeIds, double dtSec, long unix)
        {
            var outcomes = new List<HoldOutcome>();

            while (received.TryDequeue(out var c))
            {
                // Another simulator's route: not our vehicle, stay silent.
                if (!routeIds.Contains(c.RouteId)) continue;
                Console.WriteLine($"🎛️  {c.VehicleId}: hold {c.HoldSeconds} s at stop {c.StopId}");
                outcomes.AddRange(executor.Accept(
                    new HoldRequest(c.CommandId, c.VehicleId, c.TripId, c.StopId, c.HoldSeconds, c.ExpiresAt), unix));
            }
            outcomes.AddRange(executor.Step(dtSec, unix));

            foreach (var outcome in outcomes)
            {
                var request = outcome.Request;
                var routeId = RouteOf(request.VehicleId);
                if (routeId is null) continue;
                Console.WriteLine(outcome.Applied
                    ? $"⏸️  {request.VehicleId}: holding {request.HoldSec} s at stop {request.StopId}"
                    : $"⚠️ {request.VehicleId}: command not applied ({outcome.Reason})");
                await client.EnqueueAsync(new MqttApplicationMessageBuilder()
                    .WithTopic(Topics.MqttCommandAck(routeId.Value, request.VehicleId))
                    .WithPayload(ContractJson.Serialize(new HoldCommandAck
                    {
                        CommandId = request.CommandId,
                        VehicleId = request.VehicleId,
                        Status = outcome.Applied ? HoldCommandAck.Applied : HoldCommandAck.Rejected,
                        Reason = outcome.Reason,
                        Timestamp = unix
                    }))
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .Build());
            }
        }

        /// <summary>The route is part of the simulator's vehicle id (route_{routeId}_bus_{n}).</summary>
        private static int? RouteOf(string vehicleId)
        {
            var parts = vehicleId.Split('_');
            return parts.Length >= 2 && int.TryParse(parts[1], out var id) ? id : null;
        }

        public async ValueTask DisposeAsync()
        {
            await client.StopAsync();
            client.Dispose();
        }
    }
}
