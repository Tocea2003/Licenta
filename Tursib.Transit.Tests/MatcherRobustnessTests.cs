using Tursib.Transit.Experiments;
using Tursib.Transit.Geometry;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;

namespace Tursib.Transit.Tests;

/// <summary>What bad input does to the matcher's per-vehicle state (stage 5B).</summary>
public class MatcherRobustnessTests
{
    private static readonly TransitNetwork Net = SyntheticNetwork.Line(stops: 20);
    private static readonly string TripId = SyntheticNetwork.TripIdAt(8 * 3600);
    private const int Start = 8 * 3600;

    /// <summary>The bus of the 08:00 trip, <paramref name="distM"/> metres along the shape, on time.</summary>
    private static (VehicleObservation Obs, int Sec) At(double distM, bool declared)
    {
        var trip = Net.Trips[TripId];
        var pattern = Net.PatternOf(trip);
        var sec = (int)trip.ScheduledSecAt(pattern, distM);
        return (new VehicleObservation("bus", SyntheticNetwork.RouteId, 0, declared ? TripId : null,
            Net.ShapeOf(pattern).PointAt(distM), HeadingDeg: 0, SpeedKmh: 20, 1_800_000_000 + sec - Start), sec);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OneFarAwayPosition_DoesNotLoseTheTrip(bool declared)
    {
        var matcher = new TripMatcher(new MatcherOptions());
        var (a, secA) = At(5000, declared);
        Assert.Equal(TripId, matcher.Update(a, Net, secA)!.TripId);

        matcher.Update(a with { Position = new GeoPoint(44.43, 26.10) }, Net, secA + 1);

        var (b, secB) = At(5040, declared);
        var match = matcher.Update(b, Net, secB);
        Assert.Equal(TripId, match!.TripId);
        Assert.Equal(5040, match.DistanceAlongM, 1.0);
    }

    public static TheoryData<double, double> NonFinite => new()
    {
        { double.NaN, double.NaN },
        { double.PositiveInfinity, 24.15 },
    };

    [Theory]
    [MemberData(nameof(NonFinite))]
    public void ANonFinitePosition_IsNotMatched(double lat, double lon)
    {
        var matcher = new TripMatcher(new MatcherOptions());
        var (obs, sec) = At(5000, declared: true);

        Assert.Null(matcher.Update(obs with { Position = new GeoPoint(lat, lon) }, Net, sec));
    }

    [Theory]
    [MemberData(nameof(NonFinite))]
    public void AfterANonFinitePosition_TheNextValidOneIsPlacedCorrectly(double lat, double lon)
    {
        var matcher = new TripMatcher(new MatcherOptions());
        var (a, secA) = At(5000, declared: true);
        matcher.Update(a, Net, secA);
        matcher.Update(a with { Position = new GeoPoint(lat, lon) }, Net, secA + 1);

        var (b, secB) = At(5040, declared: true);
        Assert.Equal(5040, matcher.Update(b, Net, secB)!.DistanceAlongM, 1.0);
    }
}
