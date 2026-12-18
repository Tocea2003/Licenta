using Microsoft.EntityFrameworkCore;
using TursibBackend.Data;
using TursibBackend.Models;

namespace TursibBackend.Services.Gtfs;

/// <summary>Which GTFS services run on a date (calendar.txt + calendar_dates.txt).</summary>
public static class ServiceCalendarQuery
{
    /// <summary>
    /// ServiceId-urile care circulă în data dată: calendarele săptămânale valabile în acea zi,
    /// fără cele anulate în calendar_dates (exception_type 2), plus cele adăugate (exception_type 1).
    /// Datele sunt stocate ca "yyyy-MM-dd", deci comparația lexicografică e corectă.
    /// </summary>
    public static async Task<HashSet<string>> ActiveServiceIdsAsync(ApplicationDbContext db, DateOnly date, CancellationToken ct = default)
    {
        var day = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var inRange = db.ServiceCalendars
            .AsNoTracking()
            .Where(sc => string.Compare(sc.StartDate, day) <= 0 && string.Compare(sc.EndDate, day) >= 0);

        var weekly = date.DayOfWeek switch
        {
            DayOfWeek.Monday => inRange.Where(sc => sc.Monday),
            DayOfWeek.Tuesday => inRange.Where(sc => sc.Tuesday),
            DayOfWeek.Wednesday => inRange.Where(sc => sc.Wednesday),
            DayOfWeek.Thursday => inRange.Where(sc => sc.Thursday),
            DayOfWeek.Friday => inRange.Where(sc => sc.Friday),
            DayOfWeek.Saturday => inRange.Where(sc => sc.Saturday),
            _ => inRange.Where(sc => sc.Sunday)
        };

        var active = (await weekly.Select(sc => sc.ServiceId).ToListAsync(ct)).ToHashSet();

        var exceptions = await db.ServiceCalendarDates
            .AsNoTracking()
            .Where(cd => cd.Date == day)
            .ToListAsync(ct);
        foreach (var ex in exceptions)
        {
            if (ex.ExceptionType == ServiceCalendarDate.ServiceRemoved)
                active.Remove(ex.ServiceId);
            else if (ex.ExceptionType == ServiceCalendarDate.ServiceAdded)
                active.Add(ex.ServiceId);
        }

        return active;
    }
}
