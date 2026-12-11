namespace Sensored;

/// <summary>
///  Describes a completed tank fill: the settled level before and after the rise.
/// </summary>
/// <param name="DetectedAt">The time the rise was recognized as settled.</param>
/// <param name="BeforePercent">The stable level before the rise.</param>
/// <param name="AfterPercent">The settled level after the rise.</param>
internal sealed record FuelFillEvent(DateTimeOffset DetectedAt, double BeforePercent, double AfterPercent)
{
    /// <summary>
    ///  Gets the rise in percentage points.
    /// </summary>
    internal double RisePercent
        => AfterPercent - BeforePercent;
}

/// <summary>
///  Detects tank fills from noisy fuel-level readings, including fills that happen while disconnected.
/// </summary>
/// <remarks>
///  Readings are median-filtered to reject fuel slosh. A rise of at least the threshold above the
///  stable baseline starts a candidate fill; the fill completes once the level has not risen further
///  for the settle time. The baseline survives disconnects and can be restored after a restart, so a
///  fill made with the engine off is detected once readings resume.
/// </remarks>
internal sealed class FuelFillDetector
{
    /// <summary>
    ///  Gets the default fill threshold in percentage points.
    /// </summary>
    internal const double DefaultThresholdPercent = 5d;

    /// <summary>
    ///  Gets the default time without further rise before a fill is complete.
    /// </summary>
    internal static readonly TimeSpan DefaultSettleTime = TimeSpan.FromSeconds(60);

    private const int WindowSize = 5;
    private const int MinimumSamples = 3;
    private const double FurtherRisePercent = 0.5d;

    private readonly double _thresholdPercent;
    private readonly TimeSpan _settleTime;
    private readonly List<double> _window = [];
    private double _baseline;
    private bool _rising;
    private double _beforePercent;
    private double _peakPercent;
    private DateTimeOffset _lastRise;

    /// <summary>
    ///  Creates a detector, optionally starting from a level persisted by an earlier session.
    /// </summary>
    /// <param name="thresholdPercent">The minimum rise in percentage points.</param>
    /// <param name="settleTime">The time without further rise that completes a fill.</param>
    /// <param name="persistedBaselinePercent">The last stable level, or NaN when unknown.</param>
    internal FuelFillDetector(
        double thresholdPercent = DefaultThresholdPercent,
        TimeSpan? settleTime = null,
        double persistedBaselinePercent = double.NaN)
    {
        if (!double.IsFinite(thresholdPercent) || thresholdPercent <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(thresholdPercent));
        }

        _thresholdPercent = thresholdPercent;
        _settleTime = settleTime ?? DefaultSettleTime;
        ArgumentOutOfRangeException.ThrowIfLessThan(_settleTime, TimeSpan.Zero);
        _baseline = double.IsFinite(persistedBaselinePercent)
            ? persistedBaselinePercent
            : double.NaN;
    }

    /// <summary>
    ///  Gets the last stable fuel level in percent, or NaN when unknown. Persist this across sessions.
    /// </summary>
    internal double BaselinePercent
        => _baseline;

    /// <summary>
    ///  Gets whether a candidate fill is waiting to settle.
    /// </summary>
    internal bool IsRising
        => _rising;

    /// <summary>
    ///  Forgets the filter window after a disconnect while keeping the stable baseline.
    /// </summary>
    internal void ObserveDisconnected()
        => _window.Clear();

    /// <summary>
    ///  Adds one fresh fuel-level reading.
    /// </summary>
    /// <param name="time">The reading time.</param>
    /// <param name="percent">The fuel level in percent.</param>
    /// <returns>The completed fill, or <see langword="null"/>.</returns>
    internal FuelFillEvent? Observe(DateTimeOffset time, double percent)
    {
        if (!double.IsFinite(percent))
        {
            return null;
        }

        _window.Add(percent);
        if (_window.Count > WindowSize)
        {
            _window.RemoveAt(0);
        }

        if (_window.Count < MinimumSamples)
        {
            return _rising
                ? CompleteIfSettled(time)
                : null;
        }

        double level = Median();
        if (!_rising)
        {
            if (double.IsFinite(_baseline) && level >= _baseline + _thresholdPercent)
            {
                _rising = true;
                _beforePercent = _baseline;
                _peakPercent = level;
                _lastRise = time;

                return null;
            }

            _baseline = level;

            return null;
        }

        if (level < _beforePercent + _thresholdPercent)
        {
            _rising = false;
            _baseline = level;

            return null;
        }

        if (level >= _peakPercent + FurtherRisePercent)
        {
            _peakPercent = level;
            _lastRise = time;
        }

        return CompleteIfSettled(time);
    }

    private FuelFillEvent? CompleteIfSettled(DateTimeOffset time)
    {
        if (time - _lastRise < _settleTime || _window.Count < MinimumSamples)
        {
            return null;
        }

        double after = Median();
        _rising = false;
        _baseline = after;

        return new FuelFillEvent(
            DetectedAt: time,
            BeforePercent: _beforePercent,
            AfterPercent: after);
    }

    private double Median()
    {
        double[] sorted = [.. _window];
        Array.Sort(sorted);

        return sorted.Length % 2 == 1
            ? sorted[sorted.Length / 2]
            : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2d;
    }
}
