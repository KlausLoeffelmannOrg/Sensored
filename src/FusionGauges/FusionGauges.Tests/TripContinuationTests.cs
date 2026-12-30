using Sensored;

namespace FusionGauges.Tests;

/// <summary>
///  Verifies that a continued trip keeps the earlier totals and replaces the earlier checkpoint.
/// </summary>
public sealed class TripContinuationTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ContinuedSessionAddsTotalsAndKeepsTheEarlierStart()
    {
        ConsumptionBlock earlier = new(
            Start: s_start,
            Duration: TimeSpan.FromMinutes(40),
            Liters: 6d,
            Kilometers: 30d,
            SportinessPercent: 20d,
            BatteryStartPercent: 80d,
            BatteryEndPercent: 75d,
            PureBatteryTime: TimeSpan.FromMinutes(1),
            Source: ConsumptionSource.AirFlow);
        ConsumptionTracker tracker = new();
        tracker.Continue(earlier);

        for (int second = 0; second <= 60; second += 5)
        {
            tracker.Observe(Sample(s_start.AddMinutes(50).AddSeconds(second), speedKph: 60d));
        }

        ConsumptionBlock session = tracker.Session(double.NaN)!;

        Assert.Equal(s_start, session.Start);
        Assert.Equal(TimeSpan.FromMinutes(51), session.Duration);
        Assert.Equal(31d, session.Kilometers, precision: 6);
        Assert.Equal(80d, session.BatteryStartPercent);
        Assert.Same(earlier, tracker.Continued);
    }

    [Fact]
    public void ResetDropsTheContinuedSession()
    {
        ConsumptionTracker tracker = new();
        tracker.Continue(new ConsumptionBlock(
            s_start, TimeSpan.FromMinutes(1), 1d, 1d, double.NaN, double.NaN, double.NaN, TimeSpan.Zero, ConsumptionSource.FuelRate));

        tracker.Reset();

        Assert.Null(tracker.Session(double.NaN));
        Assert.Null(tracker.Continued);
    }

    [Theory]
    [InlineData(29, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    [InlineData(-5, false)]
    public void ContinuesOnlyWithinTheWindow(int minutesSinceEnd, bool expected)
        => Assert.Equal(
            expected,
            MainForm.IsWithinContinuationWindow(
                ended: s_start,
                now: s_start.AddMinutes(minutesSinceEnd),
                window: TimeSpan.FromMinutes(30)));

    private static ConsumptionSample Sample(DateTimeOffset time, double speedKph)
        => new(
            Time: time,
            SpeedKph: speedKph,
            Rpm: 1500d,
            FuelLevelPercent: double.NaN,
            FuelRateLitersPerHour: 6d,
            MassAirFlowGramsPerSecond: double.NaN,
            CommandedThrottlePercent: double.NaN,
            ActualThrottlePercent: double.NaN,
            BatteryPercent: double.NaN);
}
