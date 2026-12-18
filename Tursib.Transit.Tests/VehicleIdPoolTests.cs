using Tursib.Transit.Simulation;

namespace Tursib.Transit.Tests;

public class VehicleIdPoolTests
{
    [Fact]
    public void AcquireGivesTheRoutePrefixedId_AndCountsUpPerRoute()
    {
        var pool = new VehicleIdPool();
        Assert.Equal("route_12_bus_0", pool.Acquire(12));
        Assert.Equal("route_12_bus_1", pool.Acquire(12));
        Assert.Equal("route_5_bus_0", pool.Acquire(5)); // separate counter per route
        Assert.Equal("route_12_bus_2", pool.Acquire(12));
    }

    [Fact]
    public void ReleasedIndexIsReused_LowestFirst()
    {
        var pool = new VehicleIdPool();
        var a = pool.Acquire(1); // bus_0
        var b = pool.Acquire(1); // bus_1
        var c = pool.Acquire(1); // bus_2

        pool.Release(1, b); // free bus_1
        Assert.Equal("route_1_bus_1", pool.Acquire(1)); // reuse the lowest free index

        pool.Release(1, a); // free bus_0
        pool.Release(1, c); // free bus_2
        Assert.Equal("route_1_bus_0", pool.Acquire(1));
        Assert.Equal("route_1_bus_2", pool.Acquire(1));
        Assert.Equal("route_1_bus_3", pool.Acquire(1)); // pool empty again, grow
    }

    [Fact]
    public void IndexOf_ParsesTheBusIndex()
    {
        Assert.Equal(7, VehicleIdPool.IndexOf("route_12_bus_7"));
        Assert.Equal(0, VehicleIdPool.IndexOf("route_1_bus_0"));
        Assert.Equal(-1, VehicleIdPool.IndexOf("not_a_vehicle"));
        Assert.Equal(-1, VehicleIdPool.IndexOf("route_1_bus_x"));
    }

    [Fact]
    public void ReleaseOfUnknownId_IsIgnored()
    {
        var pool = new VehicleIdPool();
        pool.Release(1, "garbage"); // must not throw
        Assert.Equal("route_1_bus_0", pool.Acquire(1));
    }
}
