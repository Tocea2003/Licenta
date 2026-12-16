using Tursib.Transit.Gtfs;

namespace Tursib.Transit.Tests;

public class ServiceClockTests
{
    private static long Unix(int y, int mo, int d, int h, int mi, int s = 0) =>
        new DateTimeOffset(y, mo, d, h, mi, s, TimeSpan.Zero).ToUnixTimeSeconds();

    [Fact]
    public void Bucharest_IsUtcPlus2_InWinter()
    {
        var (date, sec) = ServiceClock.Bucharest().At(Unix(2026, 1, 15, 10, 0));
        Assert.Equal(new DateOnly(2026, 1, 15), date);
        Assert.Equal(12 * 3600, sec);
    }

    [Fact]
    public void Bucharest_IsUtcPlus3_InSummer()
    {
        var (date, sec) = ServiceClock.Bucharest().At(Unix(2026, 7, 15, 10, 0));
        Assert.Equal(new DateOnly(2026, 7, 15), date);
        Assert.Equal(13 * 3600, sec);
    }

    [Fact]
    public void Offset_ShiftsTheClock()
    {
        var clock = ServiceClock.Bucharest(TimeSpan.FromMinutes(90));
        var (_, sec) = clock.At(Unix(2026, 1, 15, 10, 0));
        Assert.Equal(13 * 3600 + 30 * 60, sec);

        var back = new ServiceClock(TimeZoneInfo.Utc, TimeSpan.FromHours(-11));
        Assert.Equal((new DateOnly(2026, 1, 14), 23 * 3600), back.At(Unix(2026, 1, 15, 10, 0)));
    }

    [Fact]
    public void Date_RollsOverAtLocalMidnight()
    {
        var clock = ServiceClock.Bucharest();
        Assert.Equal((new DateOnly(2026, 1, 15), 86_399), clock.At(Unix(2026, 1, 15, 21, 59, 59)));
        Assert.Equal((new DateOnly(2026, 1, 16), 0), clock.At(Unix(2026, 1, 15, 22, 0, 0)));
        // Summer: midnight is 21:00 UTC
        Assert.Equal((new DateOnly(2026, 7, 16), 0), clock.At(Unix(2026, 7, 15, 21, 0, 0)));
    }

    [Fact]
    public void At_DateTimeOffset_MatchesUnixSeconds()
    {
        var clock = ServiceClock.Bucharest();
        var instant = new DateTimeOffset(2026, 3, 1, 6, 30, 0, TimeSpan.Zero);
        Assert.Equal(clock.At(instant.ToUnixTimeSeconds()), clock.At(instant));
    }
}
