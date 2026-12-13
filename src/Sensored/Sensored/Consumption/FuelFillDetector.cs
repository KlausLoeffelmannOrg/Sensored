namespace Sensored;

/// <summary>
///  Describes a completed tank fill: the minimum before the rise and its peak.
/// </summary>
/// <param name="DetectedAt">The time the rise was recognized as settled.</param>
/// <param name="BeforePercent">The minimum level before the rise.</param>
/// <param name="AfterPercent">The peak level after the rise.</param>
internal sealed record FuelFillEvent(DateTimeOffset DetectedAt, double BeforePercent, double AfterPercent)
{
    /// <summary>
    ///  Gets the time of the lowest observed level before the rise, when known.
    /// </summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>
    ///  Gets the rise in percentage points.
    /// </summary>
    internal double RisePercent
        => AfterPercent - BeforePercent;
}

/// <summary>
///  Preserves a pre-fill minimum and an unfinished rise across application restarts.
/// </summary>
internal sealed record FuelFillDetectorState(
    double? BaselinePercent,
    DateTimeOffset? BaselineAt,
    bool IsRising,
    double BeforePercent,
    DateTimeOffset? StartedAt,
    double PeakPercent,
    DateTimeOffset LastRise,
    TimeSpan LongestRiseInterval = default,
    bool IsReportedFill = false);

/// <summary>
///  Records the driver-reported amount with the observed or corrected fill levels and dates.
/// </summary>
internal sealed record FuelFillReport(FuelFillEvent Fill, double FilledLiters, DateTimeOffset ReportedAt);

/// <summary>
///  Detects tank fills from noisy fuel-level readings, including fills that happen while disconnected.
/// </summary>
/// <remarks>
///  Readings are median-filtered to reject fuel slosh. A rise of at least the threshold above the
///  pre-rise minimum confirms a candidate fill. Even sub-threshold increases retain that minimum.
///  Every further increase restarts the settle timer; completion records the peak, not a later
///  falling reading. The settle window is at least twice the longest observed rise interval to
///  accommodate slowly stepping gauges. The minimum, its date and an unfinished rise survive restarts.
/// </remarks>
internal sealed class FuelFillDetector
{
    /// <summary>
    ///  Gets the default fill threshold in percentage points.
    /// </summary>
    internal const double DefaultThresholdPercent = 5d;

    /// <summary>
    ///  Gets the default minimum time without further rise before a fill is complete.
    /// </summary>
    internal static readonly TimeSpan DefaultSettleTime = TimeSpan.FromSeconds(60);

    private const int WindowSize = 5;
    private const int MinimumSamples = 3;
    private const double ReportedFillThresholdPercent = 1d;
    private readonly double _thresholdPercent;
    private readonly TimeSpan _settleTime;
    private readonly List<(double Percent, DateTimeOffset Time)> _window = [];
    private double _baseline;
    private DateTimeOffset? _baselineAt;
    private bool _rising;
    private double _beforePercent;
    private DateTimeOffset? _startedAt;
    private double _peakPercent;
    private DateTimeOffset _lastRise;
    private TimeSpan _longestRiseInterval;
    private bool _measureRiseInterval;
    private bool _reportedFill;
    private DateTimeOffset? _lastObservation;

    /// <summary>
    ///  Creates a detector, optionally starting from a level persisted by an earlier session.
    /// </summary>
    /// <param name="thresholdPercent">The minimum rise in percentage points.</param>
    /// <param name="settleTime">The minimum time without further rise that completes a fill.</param>
    /// <param name="persistedBaselinePercent">The last stable level, or NaN when unknown.</param>
    /// <param name="persistedState">The minimum, date and unfinished rise from an earlier session.</param>
    internal FuelFillDetector(
        double thresholdPercent = DefaultThresholdPercent,
        TimeSpan? settleTime = null,
        double persistedBaselinePercent = double.NaN,
        FuelFillDetectorState? persistedState = null)
    {
        if (!double.IsFinite(thresholdPercent) || thresholdPercent <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(thresholdPercent));
        }

        _thresholdPercent = thresholdPercent;
        _settleTime = settleTime ?? DefaultSettleTime;
        ArgumentOutOfRangeException.ThrowIfLessThan(_settleTime, TimeSpan.Zero);
        _baseline = double.IsFinite(persistedBaselinePercent) && persistedBaselinePercent is >= 0d and <= 100d
            ? persistedBaselinePercent
            : double.NaN;
        if (persistedState is { BaselinePercent: >= 0d and <= 100d } state)
        {
            _baseline = state.BaselinePercent.Value;
            _baselineAt = state.BaselineAt;
            if (state.IsRising && state.BeforePercent is >= 0d and <= 100d
                && (state.PeakPercent > state.BeforePercent
                    || (state.IsReportedFill && state.PeakPercent == state.BeforePercent))
                && state.PeakPercent <= 100d)
            {
                _rising = true;
                _beforePercent = state.BeforePercent;
                _startedAt = state.StartedAt;
                _peakPercent = state.PeakPercent;
                _lastRise = state.LastRise;
                _longestRiseInterval = state.LongestRiseInterval > TimeSpan.Zero
                    ? state.LongestRiseInterval
                    : TimeSpan.Zero;
                _reportedFill = state.IsReportedFill;
            }
        }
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
    ///  Gets the serializable state; unknown levels use null rather than NaN.
    /// </summary>
    internal FuelFillDetectorState CaptureState()
        => new(
            double.IsFinite(_baseline) ? _baseline : null,
            _baselineAt,
            _rising,
            _rising ? _beforePercent : 0d,
            _rising ? _startedAt : null,
            _rising ? _peakPercent : 0d,
            _rising ? _lastRise : default,
            _rising ? _longestRiseInterval : default,
            _reportedFill);

    /// <summary>
    ///  Pins a driver-reported starting level while waiting for a damped gauge to catch up.
    /// </summary>
    internal void BeginReportedFill(FuelFillEvent fill)
    {
        _window.Clear();
        _baseline = fill.BeforePercent;
        _baselineAt = fill.StartedAt ?? fill.DetectedAt;
        _beforePercent = _baseline;
        _startedAt = _baselineAt;
        _peakPercent = _baseline;
        _lastRise = fill.DetectedAt;
        _longestRiseInterval = TimeSpan.Zero;
        _measureRiseInterval = false;
        _reportedFill = true;
        _rising = true;
    }

    /// <summary>
    ///  Suggests editable levels and a date for a manually reported fill without assuming a full tank.
    /// </summary>
    internal FuelFillEvent SuggestFill(DateTimeOffset time, double currentPercent)
        => new(
            time,
            double.IsFinite(_baseline) ? _baseline : 0d,
            _rising ? _peakPercent : double.IsFinite(currentPercent) ? currentPercent : 0d)
        {
            StartedAt = _rising ? _startedAt : _baselineAt
        };

    /// <summary>
    ///  Accepts a manual report as the new baseline, avoiding a second automatic report of the same rise.
    /// </summary>
    internal void AcceptFill(FuelFillEvent fill)
    {
        _rising = false;
        _reportedFill = false;
        _baseline = fill.AfterPercent;
        _baselineAt = fill.DetectedAt;
        _window.Clear();
    }

    /// <summary>
    ///  Forgets the filter window after a disconnect while keeping the stable baseline.
    /// </summary>
    internal void ObserveDisconnected()
    {
        _window.Clear();
        _measureRiseInterval = false;
    }

    /// <summary>
    ///  Adds one fresh fuel-level reading.
    /// </summary>
    /// <param name="time">The reading time.</param>
    /// <param name="percent">The fuel level in percent.</param>
    /// <returns>The completed fill, or <see langword="null"/>.</returns>
    internal FuelFillEvent? Observe(DateTimeOffset time, double percent)
    {
        if (!double.IsFinite(percent) || percent is < 0d or > 100d
            || (_lastObservation is { } previous && time <= previous))
        {
            return null;
        }

        _lastObservation = time;
        _window.Add((percent, time));
        if (_window.Count > WindowSize)
        {
            _window.RemoveAt(0);
        }

        if (_window.Count < MinimumSamples)
        {
            return null;
        }

        double level = Median();
        if (!_rising)
        {
            if (double.IsFinite(_baseline) && level > _baseline)
            {
                _rising = true;
                _beforePercent = _baseline;
                _startedAt = _baselineAt;
                _peakPercent = level;
                _lastRise = time;
                _longestRiseInterval = TimeSpan.Zero;
                _measureRiseInterval = true;

                return null;
            }

            _baseline = level;
            _baselineAt = LevelTime(level);

            return null;
        }

        if (!_reportedFill
            && (level <= _beforePercent
                || (level < _beforePercent + _thresholdPercent && _peakPercent - level >= _thresholdPercent)))
        {
            _rising = false;
            _baseline = level;
            _baselineAt = LevelTime(level);

            return null;
        }

        if (level > _peakPercent)
        {
            if (_measureRiseInterval)
            {
                TimeSpan interval = time - _lastRise;
                if (interval > _longestRiseInterval)
                {
                    _longestRiseInterval = interval;
                }
            }

            _measureRiseInterval = true;
            _peakPercent = level;
            _lastRise = time;
        }

        return CompleteIfSettled(time);
    }

    private FuelFillEvent? CompleteIfSettled(DateTimeOffset time)
    {
        // Quantized, damped levels can pause between steps longer than the configured settle time.
        TimeSpan observedSettleTime = TimeSpan.FromTicks(
            Math.Min(_longestRiseInterval.Ticks, TimeSpan.MaxValue.Ticks / 2) * 2);
        TimeSpan settleTime = observedSettleTime > _settleTime ? observedSettleTime : _settleTime;
        double threshold = _reportedFill ? ReportedFillThresholdPercent : _thresholdPercent;
        if (time - _lastRise < settleTime || _window.Count < MinimumSamples
            || _peakPercent - _beforePercent < threshold)
        {
            return null;
        }

        _rising = false;
        _reportedFill = false;
        _baselineAt = time;
        _baseline = _peakPercent;

        return new FuelFillEvent(
            DetectedAt: time,
            BeforePercent: _beforePercent,
            AfterPercent: _peakPercent)
        {
            StartedAt = _startedAt
        };
    }

    private double Median()
    {
        double[] sorted = [.. _window.Select(sample => sample.Percent)];
        Array.Sort(sorted);

        return sorted.Length % 2 == 1
            ? sorted[sorted.Length / 2]
            : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2d;
    }

    private DateTimeOffset LevelTime(double level)
        => _window.Last(sample => sample.Percent <= level).Time;
}
