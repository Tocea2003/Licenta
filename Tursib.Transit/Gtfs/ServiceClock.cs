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

    /// <summary>
    /// The instant GTFS times of <paramref name="date"/> count from: local noon minus 12 h.
    /// That is local midnight except on the two days the clocks change.
    /// </summary>
    public DateTimeOffset DayStart(DateOnly date)
    {
        var noon = TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(new TimeOnly(12, 0)), _tz);
        return new DateTimeOffset(noon, TimeSpan.Zero).AddHours(-12);
    }

    /// <summary>
    /// A local wall-clock time as seconds of the service day <paramref name="date"/> (negative
    /// before it, past 86 400 after it). A time the clocks skip over is read as one hour later.
    /// </summary>
    public int ServiceSec(DateOnly date, DateTime wall)
    {
        var local = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        if (_tz.IsInvalidTime(local)) local = local.AddHours(1);
        var utc = TimeZoneInfo.ConvertTimeToUtc(local, _tz);
        return (int)(utc - DayStart(date).UtcDateTime).TotalSeconds;
    }

    /// <summary>The local wall-clock time of second <paramref name="serviceSec"/> of a service day.</summary>
    public DateTime WallClock(DateOnly date, int serviceSec) =>
        TimeZoneInfo.ConvertTimeFromUtc(DayStart(date).UtcDateTime.AddSeconds(serviceSec), _tz);

    /// <summary>The local service date now.</summary>
    public DateOnly Today(TimeProvider? time = null) => At((time ?? TimeProvider.System).GetUtcNow()).Date;
}
