namespace Tursib.Transit.Gtfs;

/// <summary>
/// Maps wall-clock instants to (local date, seconds since local midnight) in the agency's
/// time zone (Europe/Bucharest for Tursib). <c>offset</c> shifts the clock, e.g. to replay
/// or simulate another time of day.
/// <para>
/// Times after midnight that GTFS writes as 24:xx:xx belong to the previous service day;
/// callers that need that view can look at <c>(Date.AddDays(-1), Sec + 86400)</c> as well.
/// </para>
/// </summary>
public sealed class ServiceClock
{
    public const string BucharestTimeZoneId = "Europe/Bucharest";

    private readonly TimeZoneInfo _tz;
    private readonly TimeSpan _offset;

    public ServiceClock(TimeZoneInfo tz, TimeSpan offset = default)
    {
        _tz = tz ?? throw new ArgumentNullException(nameof(tz));
        _offset = offset;
    }

    /// <summary>A clock for Europe/Bucharest.</summary>
    public static ServiceClock Bucharest(TimeSpan offset = default) =>
        new(TimeZoneInfo.FindSystemTimeZoneById(BucharestTimeZoneId), offset);

    public TimeZoneInfo TimeZone => _tz;

    public TimeSpan Offset => _offset;

    /// <summary>Local date and seconds since local midnight at <paramref name="unixSeconds"/> (+ offset).</summary>
    public (DateOnly Date, int Sec) At(long unixSeconds)
    {
        var instant = DateTimeOffset.FromUnixTimeSeconds(unixSeconds) + _offset;
        var local = TimeZoneInfo.ConvertTime(instant, _tz);
        return (DateOnly.FromDateTime(local.DateTime), (int)local.TimeOfDay.TotalSeconds);
    }

    /// <summary>Same as <see cref="At(long)"/> for a <see cref="DateTimeOffset"/>.</summary>
    public (DateOnly Date, int Sec) At(DateTimeOffset instant) => At(instant.ToUnixTimeSeconds());

    /// <summary>The local service date now.</summary>
    public DateOnly Today(TimeProvider? time = null) => At((time ?? TimeProvider.System).GetUtcNow()).Date;
}
