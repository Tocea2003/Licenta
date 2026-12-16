namespace Tursib.Transit.Geometry;

/// <summary>A WGS84 coordinate in decimal degrees.</summary>
public readonly record struct GeoPoint(double Lat, double Lon);

/// <summary>A point in a local tangent plane, in metres east (X) and north (Y) of an origin.</summary>
public readonly record struct LocalPoint(double X, double Y);

/// <summary>
/// Distances and bearings on the sphere, plus a local equirectangular projection for the
/// short-range vector math (projections onto segments). Over a few hundred metres, the
/// size of a shape segment, the equirectangular error is far below GPS noise.
/// </summary>
public static class Geodesy
{
    /// <summary>Mean Earth radius (IUGG), metres.</summary>
    public const double EarthRadiusM = 6_371_008.8;

    private const double DegToRad = Math.PI / 180.0;
    private const double RadToDeg = 180.0 / Math.PI;

    /// <summary>Great-circle distance in metres.</summary>
    public static double HaversineM(GeoPoint a, GeoPoint b)
    {
        var dLat = (b.Lat - a.Lat) * DegToRad;
        var dLon = (b.Lon - a.Lon) * DegToRad;
        var sinLat = Math.Sin(dLat / 2);
        var sinLon = Math.Sin(dLon / 2);
        var h = sinLat * sinLat + Math.Cos(a.Lat * DegToRad) * Math.Cos(b.Lat * DegToRad) * sinLon * sinLon;
        return 2 * EarthRadiusM * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
    }

    /// <summary>Initial bearing from <paramref name="a"/> to <paramref name="b"/>, degrees clockwise from north in [0, 360).</summary>
    public static double BearingDeg(GeoPoint a, GeoPoint b)
    {
        var lat1 = a.Lat * DegToRad;
        var lat2 = b.Lat * DegToRad;
        var dLon = (b.Lon - a.Lon) * DegToRad;
        var y = Math.Sin(dLon) * Math.Cos(lat2);
        var x = Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon);
        return NormalizeDeg(Math.Atan2(y, x) * RadToDeg);
    }

    /// <summary>Maps any angle to [0, 360).</summary>
    public static double NormalizeDeg(double deg)
    {
        var r = deg % 360.0;
        if (r < 0) r += 360.0;
        return r >= 360.0 ? 0.0 : r;
    }

    /// <summary>Smallest absolute difference between two bearings, in [0, 180].</summary>
    public static double AngleDiffDeg(double a, double b)
    {
        var d = Math.Abs(NormalizeDeg(a) - NormalizeDeg(b));
        return d > 180.0 ? 360.0 - d : d;
    }

    /// <summary>Equirectangular projection of <paramref name="p"/> around <paramref name="origin"/>, metres.</summary>
    public static LocalPoint ToLocal(GeoPoint origin, GeoPoint p)
    {
        var cosLat = Math.Cos(origin.Lat * DegToRad);
        return new LocalPoint(
            (p.Lon - origin.Lon) * DegToRad * EarthRadiusM * cosLat,
            (p.Lat - origin.Lat) * DegToRad * EarthRadiusM);
    }

    /// <summary>Inverse of <see cref="ToLocal"/>.</summary>
    public static GeoPoint FromLocal(GeoPoint origin, LocalPoint p)
    {
        var cosLat = Math.Cos(origin.Lat * DegToRad);
        return new GeoPoint(
            origin.Lat + p.Y / EarthRadiusM * RadToDeg,
            origin.Lon + p.X / (EarthRadiusM * cosLat) * RadToDeg);
    }

    /// <summary>Linear interpolation between two coordinates (fine for short segments).</summary>
    public static GeoPoint Lerp(GeoPoint a, GeoPoint b, double t) =>
        new(a.Lat + (b.Lat - a.Lat) * t, a.Lon + (b.Lon - a.Lon) * t);
}
