using Tursib.Transit.Gtfs;

namespace Tursib.Transit.Tests;

public class GtfsTimeTests
{
    [Theory]
    [InlineData("00:00:00", 0)]
    [InlineData("08:05:30", 8 * 3600 + 5 * 60 + 30)]
    [InlineData("8:05:30", 8 * 3600 + 5 * 60 + 30)]
    [InlineData(" 23:59:59 ", 86_399)]
    [InlineData("24:21:10", 24 * 3600 + 21 * 60 + 10)]
    [InlineData("27:00:00", 27 * 3600)]
    [InlineData("100:00:00", 360_000)]
    public void ParsesValidTimes(string value, int expected) => Assert.Equal(expected, GtfsTime.ParseSeconds(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("08:05")]
    [InlineData("08:5:00")]
    [InlineData("08:60:00")]
    [InlineData("08:00:60")]
    [InlineData("-1:00:00")]
    [InlineData("ab:cd:ef")]
    [InlineData("08:00:00:00")]
    [InlineData(":00:00")]
    [InlineData("1000:00:00")]
    public void ReturnsMinusOneForInvalidInput(string? value) => Assert.Equal(-1, GtfsTime.ParseSeconds(value));

    [Fact]
    public void FormatRoundTrips()
    {
        Assert.Equal("24:21:10", GtfsTime.Format(GtfsTime.ParseSeconds("24:21:10")));
        Assert.Equal("08:05:00", GtfsTime.Format(GtfsTime.ParseSeconds("8:05:00")));
    }
}
