using Tursib.Transit.Experiments;
using Tursib.Transit.Network;
using Tursib.Transit.Simulation;
using Tursib.Transit.WhatIf;

namespace Tursib.Transit.Tests;

public class WhatIfTests
{
    private const int Route = SyntheticNetwork.RouteId, Stop0 = SyntheticNetwork.FirstStopId;
    private const int From = 7 * 3600, To = 10 * 3600;
    private static readonly TransitNetwork Net = SyntheticNetwork.Line();

    private static TransitNetwork Apply(params ServiceChange[] changes) => WhatIfPlanner.Apply(Net, Route, 0, From, To, changes);

    private static List<int> Starts(TransitNetwork n) => n.TripsFor(Route, 0).Select(t => t.StartSec).Where(s => s is >= From and <= To).ToList();

    [Fact]
    public void SetHeadway_ReplacesTheTripsOfTheWindow_AndKeepsTheOthers()
    {
        var changed = Apply(new SetHeadway(300));
        Assert.Equal(Enumerable.Range(0, 37).Select(i => From + 300 * i), Starts(changed));
        Assert.Equal(Net.TripsFor(Route, 0).Count(t => t.StartSec is < From or > To), changed.TripsFor(Route, 0).Count - 37);
        Assert.All(changed.TripsFor(Route, 0), t => Assert.Equal(770, t.EndSec - t.StartSec));
    }

    [Fact]
    public void AddTrips_FillsTheWidestGaps()
    {
        var changed = Apply(new AddTrips(2));
        Assert.Equal(Starts(Net).Count + 2, Starts(changed).Count);
        Assert.Contains(From + 300, Starts(changed));
        Assert.Contains(From + 900, Starts(changed));
    }

    [Fact]
    public void CloseStreet_DropsTheStops_AndDelaysEverythingAfterThem()
    {
        var changed = Apply(new CloseStreet(Stop0 + 3, Stop0 + 4, 120));
        var trip = changed.TripsFor(Route, 0)[0];
        var pattern = changed.PatternOf(trip);
        Assert.Equal(10, pattern.StopCount);
        Assert.DoesNotContain(Stop0 + 3, pattern.StopIds);
        Assert.Equal(trip.StartSec + 2 * 70, trip.ArrSec[2]);           // before the closure
        Assert.Equal(trip.StartSec + 5 * 70 + 120, trip.ArrSec[3]);     // the first stop after it
        Assert.Equal(12, Net.PatternOf(Net.TripsFor(Route, 0)[0]).StopCount);
    }

    [Fact]
    public void ChangesThatCannotBeMade_AreErrors()
    {
        Assert.Throws<ArgumentException>(() => Apply(new CloseStreet(Stop0, Stop0 + 2, 60)));       // the first stop of the line
        Assert.Throws<ArgumentException>(() => Apply(new CloseStreet(Stop0 + 4, Stop0 + 3, 60)));   // the other direction
        Assert.Throws<ArgumentException>(() => Apply(new CloseStreet(1, 2, 60)));
        Assert.Throws<ArgumentException>(() => Apply(new SetHeadway(10)));
        Assert.Throws<ArgumentException>(() => Apply(new AddTrips(500)));
        Assert.Throws<ArgumentException>(() => WhatIfPlanner.Apply(Net, 99, 0, From, To, [new AddTrips(1)]));
        Assert.Throws<ArgumentException>(() => WhatIfRunner.Run(Net, new WhatIfRequest(Route, 0, From, To, []), new SimulationOptions()));
    }

    [Fact]
    public void MoreBuses_ShortenTheWait_AndNeedMoreVehicles()
    {
        var r = WhatIfRunner.Run(Net, new WhatIfRequest(Route, 0, From, To, [new SetHeadway(300)]), SimulationOptions.Calibrated, 20);
        Assert.True(r.DeltaWaitSec.High < -100, $"{r.DeltaWaitSec}");
        Assert.Equal((2, 3), (r.Today.PeakBuses, r.Changed.PeakBuses));
        Assert.True(r.Changed.VehicleKm > 1.8 * r.Today.VehicleKm);
    }

    [Fact]
    public void AClosure_CostsTripTime_AndListsWhoLosesTheirStop()
    {
        var r = WhatIfRunner.Run(Net, new WhatIfRequest(Route, 0, From, To, [new CloseStreet(Stop0 + 3, Stop0 + 4, 300)]), SimulationOptions.Calibrated, 20);
        Assert.InRange(r.DeltaTripTimeSec.Mean, 240, 310);              // the detour, less the stops not made
        Assert.Equal(new[] { Stop0 + 3, Stop0 + 4 }, r.ClosedStops.Select(s => s.StopId));
        Assert.All(r.ClosedStops, s => Assert.InRange(s.WalkM, 395, 405));
    }
}
