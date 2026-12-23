using System.Text;
using Tursib.Contracts;
using Xunit;

namespace TursibIngestion.Tests;

/// <summary>The command channel of the live control loop (stage 4C): topics and payloads.</summary>
public class HoldCommandContractTests
{
    [Fact]
    public void CommandAndAckTopics_RoundTrip_AndAreNotPositionTopics()
    {
        var command = Topics.MqttCommand(12, "route_12_bus_0");
        var ack = Topics.MqttCommandAck(12, "route_12_bus_0");

        Assert.Equal("tursib/vehicles/12/route_12_bus_0/command", command);
        Assert.Equal((12, "route_12_bus_0"), Topics.FromMqttCommandTopic(command));
        Assert.Equal((12, "route_12_bus_0"), Topics.FromMqttCommandAckTopic(ack));
        Assert.Null(Topics.FromMqttCommandTopic(ack));
        Assert.Null(Topics.FromMqttCommandAckTopic(command));
        Assert.Null(Topics.FromMqttCommandTopic("tursib/vehicles/x/bus/command"));
        Assert.Null(Topics.VehicleIdFromMqttTopic(command));
        Assert.Null(Topics.VehicleIdFromMqttTopic(ack));
    }

    [Fact]
    public void ACommand_RoundTrips_InCamelCase()
    {
        var command = new HoldCommand
        {
            CommandId = "abc", VehicleId = "route_1_bus_0", RouteId = 1, TripId = "T1", StopId = 5,
            HoldSeconds = 40, IssuedAt = 100, ExpiresAt = 280, Policy = "threshold"
        };

        var json = ContractJson.Serialize(command);

        Assert.Contains("\"holdSeconds\":40", Encoding.UTF8.GetString(json));
        Assert.Equal(command, ContractJson.TryDeserializeCommand(json));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"vehicleId":"v"}""")]
    [InlineData("""{"schemaVersion":2,"commandId":"a","vehicleId":"v","holdSeconds":1}""")]
    [InlineData("""{"commandId":"","vehicleId":"v","status":"applied"}""")]
    public void UnusablePayloads_AreNull(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);

        Assert.Null(ContractJson.TryDeserializeCommand(bytes));
        Assert.Null(ContractJson.TryDeserializeAck(bytes));
    }
}
