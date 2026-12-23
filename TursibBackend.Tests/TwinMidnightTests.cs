using System.Globalization;
using Tursib.Transit.Matching;
using Tursib.Transit.Network;
using TursibBackend.Services.Twin;
using Xunit;

namespace TursibBackend.Tests;

/// <summary>A bus on a 24:xx trip after midnight belongs to the previous service day.</summary>
public class TwinMidnightTests
{
    private static readonly DateOnly Tuesday = TransitSeed.Wednesday.AddDays(-1);
    private const int FiveAfterMidnight = 5 * 60;
    private const int T2410Start = 24 * 3600 + 10 * 60;

    private static TransitNetwork Network(DateOnly date)
    {
        using var db = TransitSeed.NewDb();
        TransitSeed.Seed(db);
        return TransitNetworkLoader.LoadAsync(db, date).GetAwaiter().GetResult()!;
    }

    [Theory]
    [InlineData(FiveAfterMidnight, true)]   // the 24:10 trip of yesterday is about to start
    [InlineData(20 * 60, true)]             // and is under way
    [InlineData(2 * 3600, false)]           // long over
    [InlineData(8 * 3600, false)]           // the morning belongs to today
    public void JustAfterMidnight_YesterdaysLateTripsWin(int serviceSec, bool previous)
    {
        var result = ServiceDayResolver.BelongsToPreviousDay(
            Network(TransitSeed.Wednesday), Network(Tuesday), 1, serviceSec, new MatcherOptions());

        Assert.Equal(previous, result);
    }

    [Fact]
    public void WhenTheDayChanges_YesterdaysTripIsNotHeldAsTodays()
    {
        var yesterday = Network(Tuesday);
        var today = Network(TransitSeed.Wednesday);
        var matcher = new TripMatcher(new MatcherOptions());
        var obs = TwinTestHelper.OnT0800() with { DeclaredTripId = "T2410" };
        Assert.Equal("T2410", matcher.Update(obs, yesterday, T2410Start + 120)!.TripId);

        // Same vehicle, now read on today's network, where T2410 is almost a day away.
        var after = matcher.Update(obs with { DeclaredTripId = null }, today, 55 * 60);

        Assert.Null(after);
    }

    private static (NetworkState State, TransitNetwork Today) LateBusAfterMidnight()
    {
        var yesterday = Network(Tuesday);
        var today = Network(TransitSeed.Wednesday);
        var obs = TwinTestHelper.OnT0800() with { DeclaredTripId = "T2410" };
        var match = new TripMatcher(new MatcherOptions()).Update(obs, yesterday, T2410Start + 120)!;

        var state = new NetworkState();
        state.SetNetwork(today, yesterday);
        state.Update(new VehicleTwin(TwinTestHelper.PositionFor(obs), match, [], yesterday.ServiceDate));
        return (state, today);
    }

    [Fact]
    public void APredictionForYesterdaysTrip_IsCountedOnTodaysClock()
    {
        var (state, _) = LateBusAfterMidnight();

        var prediction = Assert.Single(state.StopPredictions(102));

        Assert.Equal("T2410", prediction.TripId);
        Assert.Equal(86_400, prediction.DayOffsetSec);
        // Due at 00:20 today, give or take the delay: minutes away, not a day away.
        Assert.InRange(prediction.PredictedArrivalSec - prediction.DayOffsetSec, 0, 3600);
    }

    [Fact]
    public void TripUpdates_CarryTheDateTheTripBelongsTo()
    {
        var (state, today) = LateBusAfterMidnight();

        var feed = TripUpdatesFeedBuilder.Build(state.Snapshot(), today, DateTimeOffset.UtcNow);

        Assert.Equal(Tuesday.ToString("yyyyMMdd", CultureInfo.InvariantCulture), Assert.Single(feed.Entity).TripUpdate.Trip.StartDate);
    }

    [Fact]
    public void Headways_DoNotMixTheTwoServiceDays()
    {
        var (state, today) = LateBusAfterMidnight();
        var matchToday = new TripMatcher(new MatcherOptions()).Update(TwinTestHelper.OnT0800("other"), today, 8 * 3600 + 120)!;
        var obs = TwinTestHelper.OnT0800("other");
        state.Update(new VehicleTwin(TwinTestHelper.PositionFor(obs), matchToday, [], today.ServiceDate));

        Assert.Empty(HeadwayEvaluator.Compute(state.Snapshot(), today, obs.UnixTime, 60));
    }
}
