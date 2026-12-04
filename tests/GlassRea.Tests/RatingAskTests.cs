using GlassRea.Core.Rating;

namespace GlassRea.Tests;

public class RatingAskTests
{
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static readonly TimeSpan Settled = RatingAsk.Settled;

    [Fact]
    public void ADayIsCountedOnceHoweverOftenTheWindowOpens()
    {
        Assert.Equal(1, RatingAsk.CountDay(0, null, Today));
        Assert.Equal(1, RatingAsk.CountDay(1, Today, Today));
        Assert.Equal(2, RatingAsk.CountDay(1, Today.AddDays(-5), Today));
    }

    [Fact]
    public void NotBeforeTheThirdDayOfUse()
    {
        Assert.False(RatingAsk.Due(2, null, false, Today, Settled));
        Assert.True(RatingAsk.Due(3, null, false, Today, Settled));
    }

    [Fact]
    public void AtMostOnceADay()
    {
        Assert.False(RatingAsk.Due(5, Today, false, Today, Settled));
        Assert.True(RatingAsk.Due(5, Today.AddDays(-1), false, Today, Settled));
    }

    [Fact]
    public void NeverAgainOnceRatedOrRefused() => Assert.False(RatingAsk.Due(30, Today.AddDays(-9), true, Today, Settled));

    [Fact]
    public void NotUntilTheWindowHasBeenInFrontAWhile()
    {
        Assert.False(RatingAsk.Due(5, null, false, Today, Settled - TimeSpan.FromSeconds(1)));
        Assert.True(RatingAsk.Due(5, null, false, Today, Settled));
    }
}
