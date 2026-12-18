namespace Tursib.Transit.Gtfs;

/// <summary>GTFS time-of-day values ("H:MM:SS", relative to the service day, may pass 24:00:00).</summary>
public static class GtfsTime
{
    /// <summary>
    /// Seconds since the start of the service day ("noon minus 12 h", i.e. local midnight
    /// except on DST days), or -1 when <paramref name="hhmmss"/> is not a valid GTFS time.
    /// Accepts one or more hour digits ("8:05:00", "08:05:00", "25:10:00"); minutes and
    /// seconds must be two digits below 60.
    /// </summary>
    public static int ParseSeconds(string? hhmmss)
    {
        if (string.IsNullOrWhiteSpace(hhmmss)) return -1;
        var s = hhmmss.AsSpan().Trim();

        var first = s.IndexOf(':');
        if (first <= 0) return -1;
        var rest = s[(first + 1)..];
        var second = rest.IndexOf(':');
        if (second != 2 || rest.Length != 5) return -1;

        var hours = s[..first];
        if (hours.Length > 3 || !AllDigits(hours) || !AllDigits(rest[..2]) || !AllDigits(rest[3..])) return -1;

        var h = int.Parse(hours);
        var m = (rest[0] - '0') * 10 + (rest[1] - '0');
        var sec = (rest[3] - '0') * 10 + (rest[4] - '0');
        if (m > 59 || sec > 59) return -1;
        return h * 3600 + m * 60 + sec;
    }

    /// <summary>Formats seconds as "HH:MM:SS" (hours may pass 24).</summary>
    public static string Format(int seconds)
    {
        if (seconds < 0) return "--:--:--";
        return $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    }

    private static bool AllDigits(ReadOnlySpan<char> span)
    {
        foreach (var c in span)
            if (c is < '0' or > '9') return false;
        return span.Length > 0;
    }
}
