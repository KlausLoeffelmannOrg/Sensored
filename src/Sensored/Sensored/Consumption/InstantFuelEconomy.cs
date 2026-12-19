using WarpToolkit.WinForms.DirectX.Gauges;

namespace Sensored;

/// <summary>
///  Smooths the instantaneous fuel flow and economy for a live indicator.
/// </summary>
/// <remarks>
///  Fuel flow and speed are smoothed separately with an exponential time constant, so the economy
///  follows load changes within about a second without flickering on single samples. The economy is
///  only reported at or above <see cref="MinimumEconomySpeedKph"/>; below it L/h is the meaningful figure.
///  A sample gap or an unavailable flow restarts the smoothing.
/// </remarks>
internal sealed class InstantFuelEconomy
{
    /// <summary>
    ///  Gets the speed, in km/h, below which no distance economy is reported.
    /// </summary>
    internal const double MinimumEconomySpeedKph = 5d;

    private static readonly TimeSpan s_maximumGap = TimeSpan.FromSeconds(3);

    private readonly FuelFlowModel _model = new();
    private readonly double _timeConstantSeconds;
    private DateTimeOffset? _lastTime;
    private double _smoothedSpeedKph = double.NaN;

    /// <summary>
    ///  Creates an indicator source.
    /// </summary>
    /// <param name="timeConstant">The smoothing time constant; one second when omitted.</param>
    internal InstantFuelEconomy(TimeSpan? timeConstant = null)
    {
        TimeSpan constant = timeConstant ?? TimeSpan.FromSeconds(1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(constant, TimeSpan.Zero);
        _timeConstantSeconds = constant.TotalSeconds;
    }

    /// <summary>
    ///  Gets the smoothed fuel flow in L/h, or NaN when unavailable.
    /// </summary>
    internal double LitersPerHour { get; private set; } = double.NaN;

    /// <summary>
    ///  Gets the smoothed economy in L/100 km, or NaN when unavailable or below the minimum speed.
    /// </summary>
    internal double LitersPer100Km
        => double.IsFinite(LitersPerHour)
            && double.IsFinite(_smoothedSpeedKph)
            && _smoothedSpeedKph >= MinimumEconomySpeedKph
                ? LitersPerHour * 100d / _smoothedSpeedKph
                : double.NaN;

    /// <summary>
    ///  Gets the source of the most recent fuel flow sample.
    /// </summary>
    internal FuelFlowSource Source { get; private set; }

    /// <summary>
    ///  Gets the time of the most recent sample, or <see langword="null"/> before the first or after a reset.
    /// </summary>
    internal DateTimeOffset? UpdatedAt
        => _lastTime;

    /// <summary>
    ///  Gets a counter that changes whenever the indicator values change.
    /// </summary>
    internal int Version { get; private set; }

    /// <summary>
    ///  Gets the learned idle speed used by the fuel cut heuristic.
    /// </summary>
    internal double IdleRpm
        => _model.IdleRpm;

    /// <summary>
    ///  Gets the economy in L/100 km or US mpg for the selected unit, or NaN.
    /// </summary>
    internal double Economy(D2DFuelUnit unit)
        => FuelUnits.Economy(
            liters: LitersPer100Km,
            kilometers: 100d,
            unit: unit);

    /// <summary>
    ///  Adds one sample; samples that do not advance the time are ignored.
    /// </summary>
    internal void Observe(ConsumptionSample sample)
    {
        if (_lastTime is { } last && sample.Time <= last)
        {
            return;
        }

        FuelFlowEstimate estimate = _model.Observe(sample);
        TimeSpan elapsed = _lastTime is { } previous
            ? sample.Time - previous
            : TimeSpan.MaxValue;
        bool restart = elapsed > s_maximumGap;
        double alpha = restart
            ? 1d
            : 1d - Math.Exp(-elapsed.TotalSeconds / _timeConstantSeconds);
        _lastTime = sample.Time;
        Source = estimate.Source;
        Version++;

        LitersPerHour = !double.IsFinite(estimate.LitersPerHour)
            ? double.NaN
            : restart || !double.IsFinite(LitersPerHour)
                ? estimate.LitersPerHour
                : LitersPerHour + (estimate.LitersPerHour - LitersPerHour) * alpha;

        _smoothedSpeedKph = !double.IsFinite(sample.SpeedKph)
            ? double.NaN
            : restart || !double.IsFinite(_smoothedSpeedKph)
                ? Math.Max(0d, sample.SpeedKph)
                : _smoothedSpeedKph + (Math.Max(0d, sample.SpeedKph) - _smoothedSpeedKph) * alpha;
    }

    /// <summary>
    ///  Clears the indicator, for example after a disconnect; the learned idle speed is kept.
    /// </summary>
    internal void Reset()
    {
        _lastTime = null;
        _smoothedSpeedKph = double.NaN;
        LitersPerHour = double.NaN;
        Source = FuelFlowSource.None;
        Version++;
    }
}
