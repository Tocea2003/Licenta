using Tursib.Transit.Network;

namespace Tursib.Transit.WhatIf;

/// <summary>A change to the service of one line and direction, to be tried in the simulator.</summary>
public abstract record ServiceChange;

/// <summary>Every trip starting in the window is replaced by departures at a constant headway.</summary>
public sealed record SetHeadway(int HeadwaySec) : ServiceChange;

/// <summary><paramref name="Count"/> more trips in the window, each in the middle of the widest gap left.</summary>
public sealed record AddTrips(int Count) : ServiceChange;

/// <summary>
/// A closed street: the stops from <paramref name="FirstStopId"/> to <paramref name="LastStopId"/> (in
/// travel order) are not served and the bus needs <paramref name="DetourSec"/> more to get past them.
/// </summary>
public sealed record CloseStreet(int FirstStopId, int LastStopId, int DetourSec) : ServiceChange;

/// <summary>Applies <see cref="ServiceChange"/>s to one line and direction of a network.</summary>
public static class WhatIfPlanner
{
    /// <summary>
    /// A network with only this line and direction, changed. The input is not modified. Throws
    /// <see cref="ArgumentException"/> for a change that cannot be made, so that an unchanged run is
    /// never reported as a changed one.
    /// </summary>
    public static TransitNetwork Apply(TransitNetwork net, int routeId, int directionId, int fromSec, int toSec,
        IReadOnlyList<ServiceChange> changes)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.OfType<SetHeadway>().Count() > 1 || changes.OfType<CloseStreet>().Count() > 1 || changes.OfType<AddTrips>().Count() > 1)
            throw new ArgumentException("Each kind of change can be given once.", nameof(changes));

        var trips = net.TripsFor(routeId, directionId).ToList();
        var patterns = trips.Select(net.PatternOf).DistinctBy(p => p.PatternId).ToDictionary(p => p.PatternId, StringComparer.Ordinal);
        if (net.CanonicalPattern(routeId, directionId) is not { } canonical || trips.Count == 0)
            throw new ArgumentException($"Line {routeId} has no trips in direction {directionId}.", nameof(routeId));

        // Frequency first, then extra trips, then the closure, whatever order they were given in.
        if (changes.OfType<SetHeadway>().FirstOrDefault() is { } headway) trips = Regular(trips, canonical, fromSec, toSec, headway.HeadwaySec);
        if (changes.OfType<AddTrips>().FirstOrDefault() is { } extra) trips = WithExtra(trips, fromSec, toSec, extra.Count);
        if (changes.OfType<CloseStreet>().FirstOrDefault() is { } closure) (trips, patterns) = Closed(trips, patterns, canonical, closure);

        return new TransitNetwork(net.ServiceDate, net.Stops, net.Shapes, patterns, trips.ToDictionary(t => t.TripId, StringComparer.Ordinal));
    }

    /// <summary>The stops a closure removes from the line's main pattern, in travel order.</summary>
    public static IReadOnlyList<int> ClosedStops(TripPattern canonical, CloseStreet closure)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        ArgumentNullException.ThrowIfNull(closure);
        var first = Array.IndexOf(canonical.StopIds, closure.FirstStopId);
        var last = Array.IndexOf(canonical.StopIds, closure.LastStopId);
        if (first < 0 || last < 0) throw new ArgumentException("The closed stops are not on the main route of this line and direction.");
        if (last < first) throw new ArgumentException("The first closed stop comes after the last one in this direction.");
        if (first == 0 || last == canonical.StopCount - 1) throw new ArgumentException("The first and the last stop of the line cannot be closed.");
        if (closure.DetourSec < 0) throw new ArgumentException("The detour cannot be shorter than the closed street.");
        return canonical.StopIds[first..(last + 1)];
    }

    private static ScheduledTrip Shifted(ScheduledTrip template, string id, int startSec)
    {
        var shift = startSec - template.StartSec;
        return template with
        {
            TripId = id,
            ArrSec = template.ArrSec.Select(s => s + shift).ToArray(),
            DepSec = template.DepSec.Select(s => s + shift).ToArray(),
        };
    }

    private static List<ScheduledTrip> Regular(List<ScheduledTrip> trips, TripPattern canonical, int fromSec, int toSec, int headwaySec)
    {
        if (headwaySec < 60) throw new ArgumentException("The headway must be at least one minute.");
        var templates = trips.Where(t => t.PatternId == canonical.PatternId).ToList();
        var result = trips.Where(t => t.StartSec < fromSec || t.StartSec > toSec).ToList();
        // Start where the first real departure is, so the comparison does not begin with a gap of another length.
        var start = trips.Where(t => t.StartSec >= fromSec && t.StartSec <= toSec).Select(t => t.StartSec).DefaultIfEmpty(fromSec).Min();
        for (var s = start; s <= toSec; s += headwaySec)
            result.Add(Shifted(templates.MinBy(t => (Math.Abs(t.StartSec - s), t.StartSec))!, $"whatif-h{headwaySec}-{s}", s)); // run times of that hour
        return result;
    }

    private static List<ScheduledTrip> WithExtra(List<ScheduledTrip> trips, int fromSec, int toSec, int count)
    {
        if (count < 1) throw new ArgumentException("At least one extra trip is needed.");
        var inWindow = trips.Where(t => t.StartSec >= fromSec && t.StartSec <= toSec).OrderBy(t => t.StartSec).ToList();
        if (inWindow.Count < 2) throw new ArgumentException("Extra trips need at least two scheduled ones in the window.");
        var result = trips.ToList();
        for (var k = 0; k < count; k++)
        {
            var i = Enumerable.Range(1, inWindow.Count - 1).MaxBy(j => inWindow[j].StartSec - inWindow[j - 1].StartSec);
            var gap = inWindow[i].StartSec - inWindow[i - 1].StartSec;
            if (gap < 120) throw new ArgumentException("There is no room for that many extra trips.");
            var added = Shifted(inWindow[i - 1], $"whatif-extra{k + 1}", inWindow[i - 1].StartSec + gap / 2);
            inWindow.Insert(i, added);
            result.Add(added);
        }
        return result;
    }

    private static (List<ScheduledTrip>, Dictionary<string, TripPattern>) Closed(
        List<ScheduledTrip> trips, Dictionary<string, TripPattern> patterns, TripPattern canonical, CloseStreet closure)
    {
        var closed = ClosedStops(canonical, closure).ToHashSet();
        var kept = new Dictionary<string, int[]>(StringComparer.Ordinal);     // pattern -> indexes still served
        var changed = new Dictionary<string, TripPattern>(StringComparer.Ordinal);
        foreach (var p in patterns.Values)
        {
            var open = Enumerable.Range(0, p.StopCount).Where(i => !closed.Contains(p.StopIds[i])).ToArray();
            if (open.Length < 2 || open[0] != 0 || open[^1] != p.StopCount - 1)
                throw new ArgumentException($"Some trips of this line begin or end on the closed street (pattern {p.PatternId}).");
            kept[p.PatternId] = open;
            changed[p.PatternId] = open.Length == p.StopCount ? p
                : p with { StopIds = open.Select(i => p.StopIds[i]).ToArray(), StopDistM = open.Select(i => p.StopDistM[i]).ToArray() };
        }

        var result = trips.Select(t =>
        {
            var open = kept[t.PatternId];
            if (open.Length == t.DepSec.Length) return t;
            var firstClosed = Enumerable.Range(0, t.DepSec.Length).First(i => !open.Contains(i));
            int Later(int i) => i > firstClosed ? closure.DetourSec : 0;
            return t with { ArrSec = open.Select(i => t.ArrSec[i] + Later(i)).ToArray(), DepSec = open.Select(i => t.DepSec[i] + Later(i)).ToArray() };
        }).ToList();
        return (result, changed);
    }
}
