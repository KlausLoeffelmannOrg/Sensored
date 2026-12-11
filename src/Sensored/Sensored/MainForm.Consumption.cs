using System.Diagnostics;
using System.Globalization;
using WarpToolkit.WinForms.DirectX.Gauges;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored;

/// <summary>
///  Detects tank fills, learns the tank capacity and tracks live fuel consumption from OBD2 readings.
/// </summary>
/// <remarks>
///  Consumption and fill detection are live-only; replay neither records consumption nor prompts.
/// </remarks>
public partial class MainForm
{
    private static readonly TimeSpan s_consumptionSampleInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_consumptionPresentInterval = TimeSpan.FromSeconds(2);
    private const double SlowMetricMaximumAgeSeconds = 15d;
    private const double FastMetricMaximumAgeSeconds = 3d;
    private const double PersistBaselineStepPercent = 1d;

    private readonly ConsumptionTracker _consumption = new();
    private FuelFillDetector _fillDetector = new();
    private FuelTank _fuelTank = FuelTank.Unknown;
    private FuelFillEvent? _pendingFill;
    private DateTimeOffset? _lastFuelLevelTimestamp;
    private DateTimeOffset _lastConsumptionSample;
    private long _lastConsumptionPresent;
    private int _presentedConsumptionVersion = -1;
    private bool _consumptionConnected;
    private bool _fillPromptOpen;
    private double _persistedFuelBaseline = double.NaN;
    private ConsumptionOptions? _appliedConsumptionOptions;

    private void SetupConsumption()
    {
        (double learned, double lastLevel) = DemoSettings.LoadFuelState(_userSettings);
        _persistedFuelBaseline = lastLevel;
        _fuelTank = new FuelTank(learned, _options.Consumption.TankCapacityOverrideLiters);
        _fillDetector = CreateFillDetector(_options.Consumption, lastLevel);
        _appliedConsumptionOptions = _options.Consumption;
        _obdView.FuelUnitCycleRequested += OnFuelUnitCycleRequested;
    }

    private static FuelFillDetector CreateFillDetector(ConsumptionOptions options, double baselinePercent)
        => new(
            thresholdPercent: options.FillThresholdPercent,
            settleTime: TimeSpan.FromSeconds(options.FillSettleSeconds),
            persistedBaselinePercent: baselinePercent);

    /// <summary>
    ///  Applies changed consumption options without losing the fill baseline or the session.
    /// </summary>
    private void ApplyConsumptionOptions()
    {
        ConsumptionOptions options = _options.Consumption;
        if (_appliedConsumptionOptions is { } applied
            && (applied.FillThresholdPercent != options.FillThresholdPercent
                || applied.FillSettleSeconds != options.FillSettleSeconds))
        {
            _fillDetector = CreateFillDetector(options, _fillDetector.BaselinePercent);
        }

        _fuelTank = _fuelTank with { OverrideLiters = options.TankCapacityOverrideLiters };
        if (options.ForgetLearnedCapacity)
        {
            options = options with { ForgetLearnedCapacity = false };
            _options = _options with { Consumption = options };
            _fuelTank = _fuelTank with { LearnedLiters = double.NaN };
            PersistFuelState();
        }

        _appliedConsumptionOptions = options;
        _presentedConsumptionVersion = -1;
    }

    /// <summary>
    ///  Starts a new consumption session together with the trip counter.
    /// </summary>
    private void ResetConsumptionSession()
    {
        _consumption.Reset();
        _presentedConsumptionVersion = -1;
    }

    private void PersistFuelState()
        => DemoSettings.SaveFuelState(_userSettings, _fuelTank.LearnedLiters, _fillDetector.BaselinePercent);

    /// <summary>
    ///  Feeds the live snapshot into fill detection and consumption tracking, then refreshes the tab.
    /// </summary>
    private void ObserveConsumption(ObdTelemetrySnapshot snapshot, DateTimeOffset now)
    {
        if (_obdReplayActive || _shutdownStarted)
        {
            return;
        }

        if (!snapshot.Connected)
        {
            if (_consumptionConnected)
            {
                _fillDetector.ObserveDisconnected();
                _consumptionConnected = false;
                PersistFuelState();
            }
        }
        else
        {
            _consumptionConnected = true;
            ObserveFuelLevel(snapshot.Readings.FuelLevel);
            if (now - _lastConsumptionSample >= s_consumptionSampleInterval)
            {
                _lastConsumptionSample = now;
                _consumption.Observe(CreateConsumptionSample(snapshot, now));
            }
        }

        if (_pendingFill is not null)
        {
            OfferFillReport();
        }

        PresentConsumption(snapshot, now);
    }

    private void ObserveFuelLevel(ObdMetric fuelLevel)
    {
        if (fuelLevel is not { Status: ObdReadingStatus.Valid, Value: { } percent, Timestamp: { } time }
            || time == _lastFuelLevelTimestamp)
        {
            return;
        }

        _lastFuelLevelTimestamp = time;
        if (_fillDetector.Observe(time, percent) is { } fill)
        {
            _log.Information(string.Create(
                CultureInfo.InvariantCulture,
                $"{time:O}: tank fill detected, {fill.BeforePercent:0.0}% -> {fill.AfterPercent:0.0}%."));
            _pendingFill = fill;
        }

        if (!double.IsFinite(_persistedFuelBaseline)
            || Math.Abs(_fillDetector.BaselinePercent - _persistedFuelBaseline) >= PersistBaselineStepPercent)
        {
            _persistedFuelBaseline = _fillDetector.BaselinePercent;
            PersistFuelState();
        }
    }

    private static ConsumptionSample CreateConsumptionSample(ObdTelemetrySnapshot snapshot, DateTimeOffset now)
    {
        ObdReadings readings = snapshot.Readings;

        return new ConsumptionSample(
            Time: now,
            SpeedKph: Fresh(readings.Speed, FastMetricMaximumAgeSeconds),
            Rpm: Fresh(readings.Rpm, FastMetricMaximumAgeSeconds),
            FuelLevelPercent: Fresh(readings.FuelLevel, SlowMetricMaximumAgeSeconds),
            FuelRateLitersPerHour: Fresh(readings.FuelRate, SlowMetricMaximumAgeSeconds),
            MassAirFlowGramsPerSecond: Fresh(readings.MassAirFlow, SlowMetricMaximumAgeSeconds),
            CommandedThrottlePercent: Fresh(readings.CommandedThrottle, FastMetricMaximumAgeSeconds),
            ActualThrottlePercent: Fresh(readings.ActualThrottle, SlowMetricMaximumAgeSeconds),
            BatteryPercent: Fresh(readings.Battery, SlowMetricMaximumAgeSeconds));

        double Fresh(ObdMetric metric, double maximumAgeSeconds)
            => ObdTelemetryView.ReadMetric(metric, snapshot.Connected, now, maximumAgeSeconds);
    }

    private void PresentConsumption(ObdTelemetrySnapshot snapshot, DateTimeOffset now)
    {
        if (_presentedConsumptionVersion == _consumption.Version
            || (_lastConsumptionPresent != 0
                && Stopwatch.GetElapsedTime(_lastConsumptionPresent) < s_consumptionPresentInterval))
        {
            return;
        }

        _lastConsumptionPresent = Stopwatch.GetTimestamp();
        _presentedConsumptionVersion = _consumption.Version;
        double capacity = _fuelTank.CapacityLiters;
        _consumptionTabHost.Present(
            blocks: _consumption.Blocks(TimeSpan.FromMinutes(_options.Consumption.BlockMinutes), capacity),
            session: _consumption.Session(capacity),
            fuelLevelPercent: ObdTelemetryView.ReadMetric(
                snapshot.Readings.FuelLevel, snapshot.Connected, now, SlowMetricMaximumAgeSeconds),
            tank: _fuelTank,
            unit: _options.Consumption.FuelUnit,
            blockMinutes: _options.Consumption.BlockMinutes);
    }

    private void OfferFillReport()
    {
        if (_pendingFill is not { } fill || _fillPromptOpen || !IsHandleCreated)
        {
            return;
        }

        string message = string.Create(
            CultureInfo.CurrentCulture,
            $"Tank filled ({fill.BeforePercent:0}% → {fill.AfterPercent:0}%). Report the amount?");
        if (Visible && _routeMap.Visible)
        {
            _statusNotification ??= new D2DPopup();
            if (_statusNotification.IsQuestion)
            {
                return;
            }

            _pendingFill = null;
            _statusNotification.ShowQuestion(
                this,
                _routeMap.MapControl,
                message,
                ["Report", "Not now"],
                answer =>
                {
                    if (answer == 0)
                    {
                        BeginInvoke(() => ShowFuelFillDialog(fill));
                    }
                });

            return;
        }

        _pendingFill = null;
        BeginInvoke(() => ShowFuelFillDialog(fill));
    }

    private void ShowFuelFillDialog(FuelFillEvent fill)
    {
        if (_shutdownStarted || _fillPromptOpen)
        {
            return;
        }

        _fillPromptOpen = true;
        try
        {
            using FuelFillDialog dialog = new(fill, _options.Consumption.FuelUnit);
            if (dialog.ShowDialog(this) != DialogResult.OK || !double.IsFinite(dialog.FilledLiters))
            {
                return;
            }

            ApplyFillReport(fill, dialog.FilledLiters);
        }
        finally
        {
            _fillPromptOpen = false;
        }
    }

    /// <summary>
    ///  Learns the tank capacity from a reported fill amount and reports implausible amounts.
    /// </summary>
    private void ApplyFillReport(FuelFillEvent fill, double filledLiters)
    {
        FuelTank learned = _fuelTank.LearnFromFill(filledLiters, fill);
        if (ReferenceEquals(learned, _fuelTank))
        {
            NotifyStatusChange(string.Create(
                CultureInfo.CurrentCulture,
                $"Fill amount ignored: {filledLiters:0.0} L for a {fill.RisePercent:0}% rise is not a plausible tank."));

            return;
        }

        _fuelTank = learned;
        PersistFuelState();
        _userSettings?.Flush();
        _presentedConsumptionVersion = -1;
        _log.Information(string.Create(
            CultureInfo.InvariantCulture,
            $"Tank fill reported: {filledLiters:0.0} L; learned capacity {_fuelTank.LearnedLiters:0.0} L."));
        PresentObd();
    }

    private void OnFuelUnitCycleRequested()
    {
        ConsumptionOptions consumption = _options.Consumption;
        _options = _options with
        {
            Consumption = consumption with { FuelUnit = FuelUnits.Next(consumption.FuelUnit) }
        };
        DemoSettings.Save(_userSettings, _options);
        _userSettings?.Flush();
        _appliedConsumptionOptions = _options.Consumption;
        _presentedConsumptionVersion = -1;
        _lastConsumptionPresent = 0;
        PresentObd();
    }

    /// <summary>
    ///  Gets the fuel unit and capacity the instrument fuel readout uses.
    /// </summary>
    private (D2DFuelUnit Unit, double CapacityLiters) FuelDisplay
        => (_options.Consumption.FuelUnit, _fuelTank.CapacityLiters);
}
