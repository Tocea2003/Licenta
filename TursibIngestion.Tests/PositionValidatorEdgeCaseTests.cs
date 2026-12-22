using System.Text;
using Tursib.Contracts;
using TursibIngestion;
using Xunit;

namespace TursibIngestion.Tests;

/// <summary>Bad messages the main validator tests do not cover (stage 5B); same contract: one exact reason each.</summary>
public class PositionValidatorEdgeCaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);
    private const string Topic = "tursib/vehicles/12/route_12_bus_0/position";

    private static VehiclePosition Valid() => new()
    {
        VehicleId = "route_12_bus_0", RouteId = 12, Latitude = 45.7983, Longitude = 24.1256,
        Timestamp = Now.ToUnixTimeSeconds() - 1, Speed = 32.5, Heading = 90
    };

    private static ValidationResult Check(VehiclePosition p) => PositionValidator.Validate(Topic, ContractJson.Serialize(p), Now);

    private static string? Reason(string json) => PositionValidator.Validate(Topic, Encoding.UTF8.GetBytes(json), Now).Reason;

    private static string Json(string lat = "45.79", string speed = "30", string heading = "90") =>
        $$"""{"schemaVersion":1,"vehicleId":"route_12_bus_0","routeId":12,"latitude":{{lat}},"longitude":24.12,"timestamp":{{Now.ToUnixTimeSeconds()}},"speed":{{speed}},"heading":{{heading}}}""";

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"vehicleId\":\"route_12_bus_0\",\"rou")]                        // cut off mid-message
    [InlineData("{\"vehicleId\":\"route_12_bus_0\",\"latitude\":\"north\"}")]      // wrong type
    [InlineData("{\"vehicleId\":\"route_12_bus_0\",\"latitude\":NaN}")]            // NaN is not JSON
    public void UnreadablePayloads_AreMalformed(string payload) => Assert.Equal("malformed_json", Reason(payload));

    [Fact]
    public void NumbersTooLargeForADouble_AreRejectedByTheirOwnField()
    {
        Assert.Null(Reason(Json()));
        Assert.Equal("out_of_service_area", Reason(Json(lat: "1e999")));
        Assert.Equal("invalid_speed", Reason(Json(speed: "1e999")));
        Assert.Equal("invalid_heading", Reason(Json(heading: "1e999")));
    }

    [Fact]
    public void NegativeRouteAndOccupancy_AreRejected()
    {
        Assert.Equal("missing_route", Check(Valid() with { RouteId = -3 }).Reason);
        Assert.Equal("invalid_occupancy", Check(Valid() with { Occupancy = -1 }).Reason);
    }

    [Fact]
    public void LimitsAreInclusive()
    {
        Assert.True(Check(Valid() with { Speed = PositionValidator.MaxSpeedKmh, Heading = 360, Occupancy = 100 }).IsValid);
        var oldest = Now - PositionValidator.MaxAge;
        Assert.True(Check(Valid() with { Timestamp = oldest.ToUnixTimeSeconds() }).IsValid);
        Assert.Equal("stale_timestamp", Check(Valid() with { Timestamp = oldest.ToUnixTimeSeconds() - 1 }).Reason);
        var newest = Now + PositionValidator.MaxClockSkew;
        Assert.True(Check(Valid() with { Timestamp = newest.ToUnixTimeSeconds() }).IsValid);
        Assert.Equal("future_timestamp", Check(Valid() with { Timestamp = newest.ToUnixTimeSeconds() + 1 }).Reason);
    }

    [Theory]
    [InlineData(1_793_865_600_000, "future_timestamp")]   // Now in milliseconds, a common device mistake
    [InlineData(long.MaxValue, "future_timestamp")]
    [InlineData(long.MinValue, "stale_timestamp")]
    public void TimestampsNoCalendarCanHold_AreRejected(long timestamp, string reason) =>
        Assert.Equal(reason, Check(Valid() with { Timestamp = timestamp }).Reason);
}
