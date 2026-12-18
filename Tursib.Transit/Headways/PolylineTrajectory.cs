namespace Tursib.Transit.Headways;

/// <summary>
/// <see cref="ITrajectory"/> over a list of (unix time, distance) samples in time order. Distance
/// is non-decreasing apart from small GPS regressions; the first time a distance is reached is
/// returned, interpolating linearly inside the segment that first covers it.
/// </summary>
public sealed class PolylineTrajectory : ITrajectory
{
    private readonly (double Time, double Dist)[] _points;

    public PolylineTrajectory(IEnumerable<(double Time, double Dist)> points)
    {
        _points = points.OrderBy(p => p.Time).ToArray();
    }

    public int Count => _points.Length;

    public double? TimeAtDistance(double distM)
    {
        var p = _points;
        if (p.Length == 0 || double.IsNaN(distM)) return null;
        if (p.Length == 1) return Math.Abs(p[0].Dist - distM) < 1 ? p[0].Time : null;
        if (distM < p[0].Dist) return null;

        for (var i = 0; i < p.Length - 1; i++)
        {
            if (p[i + 1].Dist < distM) continue;
            var span = p[i + 1].Dist - p[i].Dist;
            if (span <= 0) return p[i].Time;
            var t = (distM - p[i].Dist) / span;
            return p[i].Time + t * (p[i + 1].Time - p[i].Time);
        }
        return null; // not reached within the sampled window
    }
}
