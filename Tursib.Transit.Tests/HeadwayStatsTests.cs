using Tursib.Transit.Headways;

namespace Tursib.Transit.Tests;

public class HeadwayStatsTests
{
    [Fact]
    public void EvenHeadways_HaveZeroCv_AndWaitIsHalfTheHeadway()
    {
        double[] h = [600, 600, 600, 600];

        Assert.Equal(0, HeadwayStats.Cv(h), 9);
        Assert.Equal(300, HeadwayStats.MeanWaitSec(h), 9);
    }

    [Fact]
    public void UnevenHeadways_RaiseTheWait()
    {
        double[] h = [2 * 60, 18 * 60]; // mean 10 min, same service rate as 10 + 10

        Assert.Equal(0.8, HeadwayStats.Cv(h), 9);
        Assert.Equal(8.2 * 60, HeadwayStats.MeanWaitSec(h), 9);
        // Identity: E[H²]/(2E[H]) = (E[H]/2)(1 + CV²)
        Assert.Equal(600.0 / 2 * (1 + 0.8 * 0.8), HeadwayStats.MeanWaitSec(h), 9);
    }

    [Fact]
    public void DegenerateInputs_AreZero()
    {
        Assert.Equal(0, HeadwayStats.Cv([]));
        Assert.Equal(0, HeadwayStats.Cv([300]));
        Assert.Equal(0, HeadwayStats.MeanWaitSec([]));
    }
}
