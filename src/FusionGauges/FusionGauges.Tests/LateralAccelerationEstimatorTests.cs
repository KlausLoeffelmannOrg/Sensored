using Sensored;

namespace FusionGauges.Tests;

/// <summary>
///  Verifies lateral acceleration derived from speed and GPS course change only.
/// </summary>
public sealed class LateralAccelerationEstimatorTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(1d)]
    [InlineData(-1d)]
    public void SteadyTurnConvergesToSpeedTimesTurnRate(double direction)
    {
        LateralAccelerationEstimator estimator = new();
        const double speed = 20d;
        const double degreesPerSecond = 5d;
        double lateral = double.NaN;

        // The course crosses north to exercise wrapping.
        for (int step = 0; step <= 40; step++)
        {
            double course = (350d + direction * degreesPerSecond * step * 0.5d + 360d) % 360d;
            lateral = estimator.Observe(s_start.AddSeconds(step * 0.5d), course, speed);
        }

        double expected = direction * speed * degreesPerSecond * Math.PI / 180d / LateralAccelerationEstimator.StandardGravity;
        Assert.Equal(expected, lateral, precision: 3);
    }

    [Fact]
    public void SlowSpeedReadsZeroAndMissingGpsHidesTheEstimate()
    {
        LateralAccelerationEstimator estimator = new();

        Assert.Equal(0d, estimator.Observe(s_start, 90d, 1d));
        Assert.True(double.IsNaN(estimator.Observe(null, 90d, 20d)));
    }

    [Fact]
    public void GapRestartsTheCourseBaseline()
    {
        LateralAccelerationEstimator estimator = new();
        estimator.Observe(s_start, 0d, 20d);

        double lateral = estimator.Observe(s_start.AddSeconds(10), 90d, 20d);

        Assert.Equal(0d, lateral);
    }
}
