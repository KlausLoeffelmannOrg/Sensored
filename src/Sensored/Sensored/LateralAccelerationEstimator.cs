namespace Sensored;

/// <summary>
///  Estimates lateral (centripetal) acceleration from vehicle speed and the change of GPS course,
///  without accelerometers or gyroscopes: a = v · dψ/dt.
/// </summary>
/// <remarks>
///  GPS course is unreliable at walking pace, so the estimate is zero below
///  <see cref="MinimumSpeedMetersPerSecond"/>. Course samples closer than
///  <see cref="MinimumIntervalSeconds"/> are skipped to limit noise; a gap longer than
///  <see cref="MaximumGapSeconds"/> restarts the course baseline.
/// </remarks>
internal sealed class LateralAccelerationEstimator
{
    /// <summary>
    ///  Gets the standard gravity in m/s².
    /// </summary>
    internal const double StandardGravity = 9.80665d;

    /// <summary>
    ///  Gets the speed below which the vehicle is treated as not turning.
    /// </summary>
    internal const double MinimumSpeedMetersPerSecond = 3d;

    /// <summary>
    ///  Gets the shortest course interval used to derive a turn rate.
    /// </summary>
    internal const double MinimumIntervalSeconds = 0.2d;

    /// <summary>
    ///  Gets the longest course interval before the baseline restarts.
    /// </summary>
    internal const double MaximumGapSeconds = 3d;

    private const double SmoothingSeconds = 0.7d;
    private const double MaximumTurnRateRadiansPerSecond = 1d;

    private DateTimeOffset? _courseTime;
    private double _courseDegrees = double.NaN;
    private double _turnRateRadiansPerSecond;

    /// <summary>
    ///  Gets the latest estimate in g; positive in a right turn, NaN while unavailable.
    /// </summary>
    internal double LateralAccelerationG { get; private set; } = double.NaN;

    /// <summary>
    ///  Observes a GPS course measurement and the current vehicle speed.
    /// </summary>
    /// <param name="courseTime">The GPS measurement time of the course.</param>
    /// <param name="courseDegrees">The course over ground, clockwise from north, or NaN.</param>
    /// <param name="speedMetersPerSecond">The vehicle speed (OBD2 or GPS), or NaN.</param>
    /// <returns>The lateral acceleration in g; positive in a right turn, NaN while unavailable.</returns>
    internal double Observe(DateTimeOffset? courseTime, double courseDegrees, double speedMetersPerSecond)
    {
        if (courseTime is not { } time || !double.IsFinite(speedMetersPerSecond))
        {
            Reset();

            return LateralAccelerationG;
        }

        if (speedMetersPerSecond < MinimumSpeedMetersPerSecond || !double.IsFinite(courseDegrees))
        {
            _courseTime = null;
            _turnRateRadiansPerSecond = 0d;
            LateralAccelerationG = 0d;

            return LateralAccelerationG;
        }

        if (_courseTime is { } previousTime && double.IsFinite(_courseDegrees))
        {
            double seconds = (time - previousTime).TotalSeconds;
            if (seconds < MinimumIntervalSeconds)
            {
                return UpdateEstimate(speedMetersPerSecond);
            }

            if (seconds <= MaximumGapSeconds)
            {
                double turn = WrapDegrees(courseDegrees - _courseDegrees) * Math.PI / 180d / seconds;
                turn = Math.Clamp(turn, -MaximumTurnRateRadiansPerSecond, MaximumTurnRateRadiansPerSecond);
                double weight = 1d - Math.Exp(-seconds / SmoothingSeconds);
                _turnRateRadiansPerSecond += (turn - _turnRateRadiansPerSecond) * weight;
            }
            else
            {
                _turnRateRadiansPerSecond = 0d;
            }
        }

        _courseTime = time;
        _courseDegrees = courseDegrees;

        return UpdateEstimate(speedMetersPerSecond);
    }

    /// <summary>
    ///  Forgets the course history and hides the estimate.
    /// </summary>
    internal void Reset()
    {
        _courseTime = null;
        _courseDegrees = double.NaN;
        _turnRateRadiansPerSecond = 0d;
        LateralAccelerationG = double.NaN;
    }

    private double UpdateEstimate(double speedMetersPerSecond)
    {
        LateralAccelerationG = speedMetersPerSecond * _turnRateRadiansPerSecond / StandardGravity;

        return LateralAccelerationG;
    }

    private static double WrapDegrees(double degrees)
    {
        double wrapped = (degrees + 180d) % 360d;

        return (wrapped < 0d ? wrapped + 360d : wrapped) - 180d;
    }
}
