using WarpToolkit.Sensors.Fusion;

namespace Sensored;

/// <summary>
///  Presents a speed sample chosen by <see cref="ObdSpeedBridge"/>.
/// </summary>
/// <param name="MetersPerSecond">The measured or bridged speed.</param>
/// <param name="Timestamp">The measurement time, or the presentation time while bridged.</param>
/// <param name="IsBridged">Whether the value continues the last OBD2 measurement through an outage.</param>
internal readonly record struct ObdBridgedSpeed(double MetersPerSecond, DateTimeOffset Timestamp, bool IsBridged);

/// <summary>
///  Keeps the speedometer on OBD2 through short outages: the last measured speed continues
///  with its recent trend, which decays to zero, until the bridge window has elapsed.
/// </summary>
/// <remarks>
///  The trend is the least-squares slope of the fresh measurements from the last second.
///  Bridged values are presentation-only; they are never fed to fusion or recordings.
/// </remarks>
internal sealed class ObdSpeedBridge
{
    private static readonly TimeSpan s_trendWindow = TimeSpan.FromSeconds(1);
    private const double TrendDecaySeconds = 1d;
    private const double MaximumTrend = 5d;

    private readonly List<(DateTimeOffset Timestamp, double MetersPerSecond)> _recent = [];

    /// <summary>
    ///  Gets or sets how long after the last fresh measurement bridged values are produced.
    ///  <see cref="TimeSpan.Zero"/> disables bridging.
    /// </summary>
    internal TimeSpan BridgeDuration { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    ///  Returns the fresh OBD2 speed, a bridged continuation during an outage, or
    ///  <see langword="null"/> once the bridge has expired and GPS should take over.
    /// </summary>
    /// <param name="measurement">The latest OBD2 speed, which may be stale or missing.</param>
    /// <param name="now">The presentation time.</param>
    internal ObdBridgedSpeed? Observe(VehicleSpeedMeasurement? measurement, DateTimeOffset now)
    {
        if (measurement?.IsFreshAt(now) == true)
        {
            Remember(measurement);

            return new(
                MetersPerSecond: measurement.MetersPerSecond,
                Timestamp: measurement.Timestamp,
                IsBridged: false);
        }

        if (_recent.Count == 0)
        {
            return null;
        }

        (DateTimeOffset lastTimestamp, double lastSpeed) = _recent[^1];
        TimeSpan outage = now - lastTimestamp;
        if (outage < TimeSpan.Zero || outage > BridgeDuration)
        {
            Reset();

            return null;
        }

        double seconds = outage.TotalSeconds;
        double trend = Math.Clamp(Trend(), -MaximumTrend, MaximumTrend);
        double extrapolated = lastSpeed + (trend * TrendDecaySeconds * (1d - Math.Exp(-seconds / TrendDecaySeconds)));

        return new(
            MetersPerSecond: Math.Max(0d, extrapolated),
            Timestamp: now,
            IsBridged: true);
    }

    /// <summary>
    ///  Forgets all measurements, for example when OBD2 is switched off or replay starts.
    /// </summary>
    internal void Reset()
        => _recent.Clear();

    private void Remember(VehicleSpeedMeasurement measurement)
    {
        if (_recent.Count > 0 && measurement.Timestamp <= _recent[^1].Timestamp)
        {
            return;
        }

        _recent.Add((measurement.Timestamp, measurement.MetersPerSecond));
        while (_recent.Count > 0 && measurement.Timestamp - _recent[0].Timestamp > s_trendWindow)
        {
            _recent.RemoveAt(0);
        }
    }

    private double Trend()
    {
        if (_recent.Count < 2)
        {
            return 0d;
        }

        DateTimeOffset origin = _recent[0].Timestamp;
        double meanTime = _recent.Average(sample => (sample.Timestamp - origin).TotalSeconds);
        double meanSpeed = _recent.Average(sample => sample.MetersPerSecond);
        double covariance = 0d;
        double variance = 0d;
        foreach ((DateTimeOffset timestamp, double speed) in _recent)
        {
            double time = (timestamp - origin).TotalSeconds - meanTime;
            covariance += time * (speed - meanSpeed);
            variance += time * time;
        }

        return variance > 0d
            ? covariance / variance
            : 0d;
    }
}
