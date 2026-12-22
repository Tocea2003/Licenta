using Tursib.Transit.Geometry;

namespace Tursib.Transit.Tests;

public class ShapeGeometryTests
{
    // Piața Mare, Sibiu, as an origin; offsets are built in metres with the local projection
    private static readonly GeoPoint Origin = new(45.7972, 24.1521);

    private static GeoPoint At(double eastM, double northM) => Geodesy.FromLocal(Origin, new LocalPoint(eastM, northM));

    /// <summary>1 km straight north.</summary>
    private static ShapeGeometry NorthLine() => new("north", [At(0, 0), At(0, 500), At(0, 1000)]);

    [Fact]
    public void CumulativeDistances_MatchHaversine()
    {
        var shape = NorthLine();
        Assert.Equal(3, shape.Points.Count);
        Assert.Equal(0, shape.CumulativeM[0]);
        Assert.Equal(1000, shape.LengthM, 0.5);
        Assert.Equal(Geodesy.HaversineM(shape.Points[0], shape.Points[1]), shape.CumulativeM[1], 1e-9);
    }

    [Fact]
    public void Constructor_RemovesConsecutiveDuplicates_AndRequiresTwoPoints()
    {
        var shape = new ShapeGeometry("dup", [At(0, 0), At(0, 0), At(0, 100), At(0, 100), At(0, 200)]);
        Assert.Equal(3, shape.Points.Count);
        Assert.Equal(200, shape.LengthM, 0.5);

        Assert.Throws<ArgumentException>(() => new ShapeGeometry("one", [At(0, 0), At(0, 0)]));
        Assert.Throws<ArgumentException>(() => new ShapeGeometry("empty", []));
    }

    [Fact]
    public void Project_MidSegment_GivesDistanceAndOffset()
    {
        var shape = NorthLine();
        var p = At(20, 730);

        var proj = shape.Project(p);

        Assert.Equal(730, proj.DistanceAlongM, 0.5);
        Assert.Equal(20, proj.OffsetM, 0.5);
        Assert.Equal(1, proj.SegmentIndex);
        Assert.True(Geodesy.AngleDiffDeg(0, proj.BearingDeg) < 0.1);
        // Offset agrees with the great-circle distance to the projected point within 1 m
        Assert.True(Math.Abs(Geodesy.HaversineM(p, proj.Point) - proj.OffsetM) < 1);
    }

    [Fact]
    public void Project_ClampsBeforeStartAndAfterEnd()
    {
        var shape = NorthLine();

        var before = shape.Project(At(5, -50));
        Assert.Equal(0, before.DistanceAlongM);
        Assert.Equal(Geodesy.HaversineM(At(5, -50), shape.Points[0]), before.OffsetM, 0.5);

        var after = shape.Project(At(-5, 1080));
        Assert.Equal(shape.LengthM, after.DistanceAlongM, 1e-6);
        Assert.Equal(Geodesy.HaversineM(At(-5, 1080), shape.Points[^1]), after.OffsetM, 0.5);
    }

    [Fact]
    public void Project_OffsetIsAccurateOnAnObliqueSegment()
    {
        // 2 km to the north-east: the local projection must still agree with haversine
        var shape = new ShapeGeometry("ne", [At(0, 0), At(1400, 1400)]);
        var p = At(800, 500);

        var proj = shape.Project(p);

        Assert.True(Math.Abs(Geodesy.HaversineM(p, proj.Point) - proj.OffsetM) < 1);
        Assert.Equal(Math.Abs(800 - 500) / Math.Sqrt(2), proj.OffsetM, 1.0);
        Assert.Equal((800 + 500) / Math.Sqrt(2), proj.DistanceAlongM, 1.0);
    }

    /// <summary>Out 1 km north on x = 0, back south on x = 15 m (the other side of the street).</summary>
    private static ShapeGeometry OutAndBack() =>
        new("oab", [At(0, 0), At(0, 1000), At(15, 1000), At(15, 0)]);

    [Fact]
    public void Project_Window_SelectsTheRightLegOfAnOutAndBackShape()
    {
        var shape = OutAndBack();
        var outboundEnd = shape.CumulativeM[1];
        var p = At(9, 400); // a bit closer to the return leg

        var unrestricted = shape.Project(p);
        Assert.True(unrestricted.DistanceAlongM > outboundEnd, "nearest overall is the return leg");

        var outbound = shape.Project(p, 0, outboundEnd);
        Assert.Equal(400, outbound.DistanceAlongM, 0.5);
        Assert.Equal(9, outbound.OffsetM, 0.5);
        Assert.Equal(0, outbound.SegmentIndex);

        var inbound = shape.Project(At(1, 400), fromM: outboundEnd);
        Assert.Equal(1000 + 15 + 600, inbound.DistanceAlongM, 1.0);
        Assert.Equal(14, inbound.OffsetM, 0.5);
        Assert.Equal(2, inbound.SegmentIndex);
        Assert.True(Geodesy.AngleDiffDeg(180, inbound.BearingDeg) < 0.1);
    }

    [Fact]
    public void Project_WindowBoundsAreClampedToTheWindow()
    {
        var shape = NorthLine();
        var proj = shape.Project(At(0, 100), fromM: 300, toM: 600);
        Assert.Equal(300, proj.DistanceAlongM, 1e-6);
        Assert.Equal(200, proj.OffsetM, 0.5);
    }

    [Fact]
    public void Project_TiesGoToTheEarliestPosition()
    {
        // Closed loop: the start point is also the end point
        var loop = new ShapeGeometry("loop", [At(0, 0), At(0, 300), At(300, 300), At(300, 0), At(0, 0)]);
        Assert.Equal(0, loop.Project(At(0, 0)).DistanceAlongM, 1e-6);
        Assert.Equal(loop.LengthM, loop.Project(At(0, 0), fromM: 600).DistanceAlongM, 1e-6);
    }

    [Fact]
    public void PointAt_And_BearingAt()
    {
        var shape = new ShapeGeometry("L", [At(0, 0), At(0, 500), At(500, 500)]);

        var mid = shape.PointAt(250);
        Assert.True(Geodesy.HaversineM(mid, At(0, 250)) < 0.5);
        var second = shape.PointAt(shape.CumulativeM[1] + 100);
        Assert.True(Geodesy.HaversineM(second, At(100, 500)) < 0.5);

        Assert.Equal(shape.Points[0], shape.PointAt(-10));
        Assert.Equal(shape.Points[^1], shape.PointAt(1e9));

        Assert.True(Geodesy.AngleDiffDeg(0, shape.BearingAt(100)) < 0.1);
        Assert.True(Geodesy.AngleDiffDeg(90, shape.BearingAt(shape.CumulativeM[1])) < 0.5, "at a vertex: the next segment");
        Assert.True(Geodesy.AngleDiffDeg(90, shape.BearingAt(shape.LengthM)) < 0.5);
    }

    [Fact]
    public void PointAt_IsTheInverseOfProject()
    {
        var shape = OutAndBack();
        foreach (var d in new[] { 0.0, 123.4, 999.0, 1007.0, 1500.0, shape.LengthM })
        {
            var proj = shape.Project(shape.PointAt(d), fromM: Math.Max(0, d - 1), toM: d + 1);
            Assert.Equal(d, proj.DistanceAlongM, 0.1);
            Assert.True(proj.OffsetM < 0.1);
        }
    }

    [Fact]
    public void Geodesy_KnownValues()
    {
        // One degree of latitude ≈ 111.2 km on the mean sphere
        Assert.Equal(111_195, Geodesy.HaversineM(new GeoPoint(45, 24), new GeoPoint(46, 24)), 1.0);
        Assert.Equal(0, Geodesy.BearingDeg(new GeoPoint(45, 24), new GeoPoint(46, 24)), 1e-9);
        Assert.Equal(90, Geodesy.BearingDeg(new GeoPoint(45, 24), new GeoPoint(45, 24.01)), 0.01);
        Assert.Equal(180, Geodesy.BearingDeg(new GeoPoint(46, 24), new GeoPoint(45, 24)), 1e-9);
        Assert.Equal(270, Geodesy.BearingDeg(new GeoPoint(45, 24.01), new GeoPoint(45, 24)), 0.01);
        Assert.Equal(10, Geodesy.AngleDiffDeg(355, 5), 1e-9);
    }

    [Theory]
    [InlineData(double.NaN, 24.15)]
    [InlineData(45.8, double.NaN)]
    [InlineData(double.PositiveInfinity, 24.15)]
    public void Project_ANonFinitePoint_IsInfinitelyFarFromTheShape(double lat, double lon)
    {
        var shape = new ShapeGeometry("S", [new GeoPoint(45.79, 24.15), new GeoPoint(45.80, 24.15)]);

        Assert.Equal(double.PositiveInfinity, shape.Project(new GeoPoint(lat, lon)).OffsetM);
    }
}
