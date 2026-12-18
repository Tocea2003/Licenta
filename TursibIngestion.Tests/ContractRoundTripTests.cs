using System.Text;
using Tursib.Contracts;
using Xunit;

namespace TursibIngestion.Tests;

public class ContractRoundTripTests
{
    private static VehiclePosition Base() => new()
    {
        VehicleId = "route_12_bus_0",
        RouteId = 12,
        Latitude = 45.7983,
        Longitude = 24.1256,
        Timestamp = 1_762_329_600,
        Speed = 32.5,
        Heading = 90,
        DirectionId = 0,
    };

    private static VehiclePosition RoundTrip(VehiclePosition p)
    {
        var bytes = ContractJson.Serialize(p);
        return ContractJson.TryDeserialize(bytes)!;
    }

    [Fact]
    public void RoundTripsWithoutATripId()
    {
        var position = Base();
        Assert.Null(position.TripId);

        var json = Encoding.UTF8.GetString(ContractJson.Serialize(position));
        Assert.DoesNotContain("tripId", json); // null fields are omitted

        var copy = RoundTrip(position);
        Assert.Null(copy.TripId);
        Assert.Equal(position.VehicleId, copy.VehicleId);
    }

    [Fact]
    public void RoundTripsWithATripId()
    {
        var position = Base() with { TripId = "1-0-abcd1234" };

        var json = Encoding.UTF8.GetString(ContractJson.Serialize(position));
        Assert.Contains("\"tripId\":\"1-0-abcd1234\"", json);

        var copy = RoundTrip(position);
        Assert.Equal("1-0-abcd1234", copy.TripId);
        Assert.Equal(VehiclePosition.CurrentSchemaVersion, copy.SchemaVersion);
    }

    [Fact]
    public void IgnoresUnknownFields_SoOlderConsumersKeepWorking()
    {
        var json = "{\"vehicleId\":\"route_1_bus_0\",\"routeId\":1,\"tripId\":\"t\",\"somethingNew\":123}";
        var copy = ContractJson.TryDeserialize(Encoding.UTF8.GetBytes(json));
        Assert.NotNull(copy);
        Assert.Equal("t", copy!.TripId);
    }
}
