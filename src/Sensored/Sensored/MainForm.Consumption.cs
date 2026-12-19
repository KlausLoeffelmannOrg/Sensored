using System.Diagnostics;
using System.Globalization;
using WarpToolkit.WinForms.DirectX.Controls;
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
    private static readonly TimeSpan s_instantEconomyPresentInterval = TimeSpan.FromMilliseconds(250);
    private const double SlowMetricMaximumAgeSeconds = 15d;
    private const double FastMetricMaximumAgeSeconds = 3d;
    private const double FuelSystemStatusMaximumAgeSeconds = 5d;
    private const double FuelCorrectionMaximumAgeSeconds = 30d;

    private readonly ConsumptionTracker _consumption = new();
    private readonly InstantFuelEconomy _instantEconomy = new();
    private FuelFillDetector _fillDetector = new();
    private FuelTank _fuelTank = FuelTank.Unknown;
    private FuelFillEvent? _pendingFill;
    private FuelFillEvent? _lastDetectedFill;
    private FuelFillReport? _pendingReportedFill;
    private DateTimeOffset? _lastFuelLevelTimestamp;
    private DateTimeOffset _lastConsumptionSample;
    private long _lastConsumptionPresent;
    private int _presentedConsumptionVersion = -1;
    private long _lastInstantEconomyPresent;
    private int _presentedInstantEconomyVersion = -1;
    private bool _consumptionConnected;
    private bool _fillPromptOpen;
    private double _lastFuelLevelPercent = double.NaN;
    private FuelFillDetectorState? _persistedDetectorState;
    private ConsumptionOptions? _appliedConsumptionOptions;

    private void SetupConsumption()
    {
        SetupVehicleProfiles();
        (double learned, double lastLevel) = DemoSettings.LoadFuelState(_userSettings);
        _fuelTank = new FuelTank(learned, _options.Consumption.TankCapacityOverrideLiters);
        FuelFillDetectorState? state = _userSettings?.Get<FuelFillDetectorState?>(
            DemoSettings.FuelFillDetectorStateKey, null);
        _fillDetector = CreateFillDetector(_options.Consumption, lastLevel, state);
        _persistedDetectorState = _fillDetector.CaptureState();
        _lastDetectedFill = _userSettings?.Get<FuelFillEvent?>(DemoSettings.LastDetectedFillKey, null);
        _pendingReportedFill = _userSettings?.Get<FuelFillReport?>(DemoSettings.PendingFuelFillReportKey, null);
        _appliedConsumptionOptions = _options.Consumption;
        _obdView.FuelUnitCycleRequested += OnFuelUnitCycleRequested;
    }

    private static FuelFillDetector CreateFillDetector(
        ConsumptionOptions options, double baselinePercent, FuelFillDetectorState? state = null)
        => new(
            thresholdPercent: options.FillThresholdPercent,
            settleTime: TimeSpan.FromSeconds(options.FillSettleSeconds),
            persistedBaselinePercent: baselinePercent,
            persistedState: state);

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
            _fillDetector = CreateFillDetector(options, _fillDetector.BaselinePercent, _fillDetector.CaptureState());
        }

        bool capacityChanged = _fuelTank.OverrideLiters != options.TankCapacityOverrideLiters
            || options.ForgetLearnedCapacity;
        _fuelTank = _fuelTank with { OverrideLiters = options.TankCapacityOverrideLiters };
        if (options.ForgetLearnedCapacity)
        {
            options = options with { ForgetLearnedCapacity = false };
            _options = _options with { Consumption = options };
            _fuelTank = _fuelTank with { LearnedLiters = double.NaN };
        }

        if (capacityChanged && !_obdReplayActive && !_fuelPersistenceSuspended)
        {
            _vehicleFuelState = _vehicleFuelState with { CapacityUpdatedAt = DateTimeOffset.UtcNow };
        }

        _appliedConsumptionOptions = options;
        PersistFuelState(immediate: true);
        _presentedConsumptionVersion = -1;
    }

    /// <summary>
    ///  Starts a new consumption session together with the trip counter.
    /// </summary>
    private void ResetConsumptionSession()
    {
        PersistFuelState(immediate: true);
        _persistedSession = null;
        _consumption.Reset();
        _presentedConsumptionVersion = -1;
    }

    private void PersistFuelState(bool immediate = false)
    {
        if (_vehicleProfile is not null)
        {
            _persistedDetectorState = _fillDetector.CaptureState();
            CheckpointSharedFuelState(force: immediate);
            return;
        }

        if (_legacyFuelStateFrozen)
        {
            return;
        }

        DemoSettings.SaveFuelState(_userSettings, _fuelTank.LearnedLiters, _fillDetector.BaselinePercent);
        _persistedDetectorState = _fillDetector.CaptureState();
        _userSettings?.Set(DemoSettings.FuelFillDetectorStateKey, _persistedDetectorState);
        _userSettings?.Set(DemoSettings.LastDetectedFillKey, _lastDetectedFill);
        _userSettings?.Set(DemoSettings.PendingFuelFillReportKey, _pendingReportedFill);
    }

    /// <summary>
    ///  Feeds the live snapshot into fill detection and consumption tracking, then refreshes the tab.
    /// </summary>
    private void ObserveConsumption(ObdTelemetrySnapshot snapshot, DateTimeOffset now)
    {
        if (_obdReplayActive || _shutdownStarted)
        {
            return;
        }

        if (!ResolveVehicleProfile(snapshot) || _vehicleProfileDialogOpen)
        {
            return;
        }

        if (!snapshot.Connected)
        {
            ObserveConsumptionDisconnected();
        }
        else
        {
            _consumptionConnected = true;
            ObserveFuelLevel(snapshot.Readings.FuelLevel);
            ConsumptionSample sample = CreateConsumptionSample(snapshot, now);
            _instantEconomy.Observe(sample);
            if (now - _lastConsumptionSample >= s_consumptionSampleInterval)
            {
                _lastConsumptionSample = now;
                _consumption.Observe(sample);
            }
        }

        if (_pendingFill is not null)
        {
            OfferFillReport();
        }

        CheckpointSharedFuelState();
        PresentConsumption(snapshot, now);
        PresentInstantEconomy();
    }

    private void PresentInstantEconomy()
    {
        if (_presentedInstantEconomyVersion == _instantEconomy.Version
            || (_lastInstantEconomyPresent != 0
                && Stopwatch.GetElapsedTime(_lastInstantEconomyPresent) < s_instantEconomyPresentInterval))
        {
            return;
        }

        _lastInstantEconomyPresent = Stopwatch.GetTimestamp();
        _presentedInstantEconomyVersion = _instantEconomy.Version;
        if (_instantEconomy.UpdatedAt is null || _instantEconomy.Source == FuelFlowSource.None)
        {
            _consumptionTabHost.ClearInstantaneousEconomy();
            return;
        }

        D2DFuelUnit unit = _options.Consumption.FuelUnit;
        bool imperial = unit == D2DFuelUnit.UsGallons;
        double economy = _instantEconomy.Economy(unit);
        if (double.IsFinite(economy))
        {
            _consumptionTabHost.PresentInstantaneousEconomy(
                economy: economy,
                unit: FuelUnits.EconomySymbol(unit),
                source: DescribeFuelFlowSource(_instantEconomy.Source));

            return;
        }

        _consumptionTabHost.PresentInstantaneousEconomy(
            economy: FuelUnits.FromLiters(_instantEconomy.LitersPerHour, unit),
            unit: imperial
                ? "gal/h"
                : "L/h",
            source: DescribeFuelFlowSource(_instantEconomy.Source));
    }

    private static string DescribeFuelFlowSource(FuelFlowSource source)
        => source switch
        {
            FuelFlowSource.EngineStopped => "engine stopped",
            FuelFlowSource.MeasuredFuelRate => "ECU fuel rate",
            FuelFlowSource.MafLambdaTrim => "air flow, lambda and trims",
            FuelFlowSource.MafStoich => "air flow (stoichiometric)",
            FuelFlowSource.FuelCut => "fuel cut",
            _ => "unavailable"
        };

    private void ObserveConsumptionDisconnected()
    {
        if (!_consumptionConnected)
        {
            return;
        }

        _fillDetector.ObserveDisconnected();
        _consumption.ObserveDisconnected();
        _instantEconomy.Reset();
        _consumptionConnected = false;
        PersistFuelState(immediate: true);
    }

    private void ObserveFuelLevel(ObdMetric fuelLevel)
    {
        if (fuelLevel is not { Status: ObdReadingStatus.Valid, Value: { } percent, Timestamp: { } time }
            || time == _lastFuelLevelTimestamp)
        {
            return;
        }

        _lastFuelLevelTimestamp = time;
        _lastFuelLevelPercent = percent;
        if (_fillDetector.Observe(time, percent) is { } fill)
        {
            _log.Information(string.Create(
                CultureInfo.InvariantCulture,
                $"{time:O}: tank fill detected, minimum at {fill.StartedAt:O}, {fill.BeforePercent:0.0}% -> peak {fill.AfterPercent:0.0}%."));
            _pendingFill = fill;
            _lastDetectedFill = fill;
            if (_pendingReportedFill is { } reported)
            {
                _pendingFill = null;
                ApplyFillReport(fill, reported.FilledLiters);
            }

            PersistFuelState(immediate: true);
            _userSettings?.Flush();
        }

        if (_fillDetector.CaptureState() != _persistedDetectorState)
        {
            PersistFuelState();
        }
    }

    private static ConsumptionSample CreateConsumptionSample(ObdTelemetrySnapshot snapshot, DateTimeOffset now)
    {
        ObdReadings readings = snapshot.Readings;
        double fuelRate = Fresh(readings.FuelRate, SlowMetricMaximumAgeSeconds);
        if (!double.IsFinite(fuelRate))
        {
            fuelRate = Fresh(readings.EngineFuelMassRate, SlowMetricMaximumAgeSeconds)
                * 3600d / ConsumptionTracker.FuelDensityGramsPerLiter;
        }

        return new ConsumptionSample(
            Time: now,
            SpeedKph: Fresh(readings.Speed, FastMetricMaximumAgeSeconds),
            Rpm: Fresh(readings.Rpm, FastMetricMaximumAgeSeconds),
            FuelLevelPercent: Fresh(readings.FuelLevel, SlowMetricMaximumAgeSeconds),
            FuelRateLitersPerHour: fuelRate,
            MassAirFlowGramsPerSecond: Fresh(readings.MassAirFlow, SlowMetricMaximumAgeSeconds),
            CommandedThrottlePercent: Fresh(readings.CommandedThrottle, FastMetricMaximumAgeSeconds),
            ActualThrottlePercent: Fresh(readings.ActualThrottle, SlowMetricMaximumAgeSeconds),
            BatteryPercent: Fresh(readings.Battery, SlowMetricMaximumAgeSeconds),
            FuelSystemStatus: Fresh(readings.FuelSystemStatus, FuelSystemStatusMaximumAgeSeconds),
            CommandedLambda: Fresh(readings.CommandedEquivalenceRatio, FuelCorrectionMaximumAgeSeconds),
            ShortTermTrimBank1Percent: Fresh(readings.ShortTermFuelTrimBank1, FuelCorrectionMaximumAgeSeconds),
            LongTermTrimBank1Percent: Fresh(readings.LongTermFuelTrimBank1, FuelCorrectionMaximumAgeSeconds),
            ShortTermTrimBank2Percent: Fresh(readings.ShortTermFuelTrimBank2, FuelCorrectionMaximumAgeSeconds),
            LongTermTrimBank2Percent: Fresh(readings.LongTermFuelTrimBank2, FuelCorrectionMaximumAgeSeconds),
            AbsoluteLoadPercent: Fresh(readings.AbsoluteLoad, FastMetricMaximumAgeSeconds),
            RelativePedalPercent: Fresh(readings.RelativeAcceleratorPedal, FastMetricMaximumAgeSeconds));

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
            _statusNotification ??= new D2DNotificationPopup();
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
                    if (answer == 0 && _lastDetectedFill == fill)
                    {
                        BeginInvoke(() =>
                        {
                            if (_lastDetectedFill == fill)
                            {
                                ShowFuelFillDialog(fill);
                            }
                        });
                    }
                });

            return;
        }

        _pendingFill = null;
        BeginInvoke(() =>
        {
            if (_lastDetectedFill == fill)
            {
                ShowFuelFillDialog(fill);
            }
        });
    }

    private void ShowFuelFillDialog(
        FuelFillEvent fill, IWin32Window? owner = null, bool waitForPeak = false)
    {
        if (_shutdownStarted || _fillPromptOpen)
        {
            return;
        }

        _fillPromptOpen = true;
        Guid? profileId = _vehicleProfile?.Id;
        long generation = Interlocked.Read(ref _obdGeneration);
        try
        {
            using FuelFillDialog dialog = new(
                fill,
                _options.Consumption.FuelUnit,
                waitForPeak,
                _pendingReportedFill?.FilledLiters ?? double.NaN);
            if (dialog.ShowDialog(owner ?? this) != DialogResult.OK || !double.IsFinite(dialog.FilledLiters))
            {
                return;
            }

            if (profileId != _vehicleProfile?.Id || generation != Interlocked.Read(ref _obdGeneration))
            {
                NotifyStatusChange("The car connection changed. The fill was not saved; select the correct car and report it again.");
                return;
            }

            if (dialog.WaitForPeak)
            {
                SavePendingFillReport(dialog.GetFill(), dialog.FilledLiters);
            }
            else
            {
                ApplyFillReport(dialog.GetFill(), dialog.FilledLiters);
            }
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
        _vehicleFuelState = _vehicleFuelState with { CapacityUpdatedAt = DateTimeOffset.UtcNow };
        _lastDetectedFill = null;
        _pendingFill = null;
        _fillDetector.AcceptFill(fill);
        DateTimeOffset reportedAt = _pendingReportedFill?.ReportedAt ?? DateTimeOffset.UtcNow;
        _pendingReportedFill = null;
        FuelFillReport report = new(fill, filledLiters, reportedAt);
        if (_vehicleProfile is not null)
        {
            _vehicleFuelState = _vehicleFuelState with { Reports = [.. _vehicleFuelState.Reports, report] };
        }
        else
        {
            FuelFillReport[] reports = _userSettings?.Get(
                DemoSettings.FuelFillReportsKey, Array.Empty<FuelFillReport>()) ?? [];
            _userSettings?.Set<FuelFillReport[]>(DemoSettings.FuelFillReportsKey, [.. reports, report]);
        }

        PersistFuelState(immediate: true);
        _userSettings?.Flush();
        _presentedConsumptionVersion = -1;
        _log.Information(string.Create(
            CultureInfo.InvariantCulture,
            $"Tank fill reported: {filledLiters:0.0} L, minimum {fill.BeforePercent:0.0}% at {fill.StartedAt:O}, peak {fill.AfterPercent:0.0}%; learned capacity {_fuelTank.LearnedLiters:0.0} L."));
        PresentObd();
    }

    private void SavePendingFillReport(FuelFillEvent fill, double filledLiters)
    {
        _pendingReportedFill = new FuelFillReport(fill, filledLiters, DateTimeOffset.UtcNow);
        _lastDetectedFill = null;
        _pendingFill = null;
        _fillDetector.BeginReportedFill(fill);
        PersistFuelState(immediate: true);
        _userSettings?.Flush();
        _log.Information(string.Create(
            CultureInfo.InvariantCulture,
            $"Fuel amount saved pending gauge settlement: {filledLiters:0.0} L, starting level {fill.BeforePercent:0.0}% at {fill.StartedAt:O}."));
        NotifyStatusChange("Fuel amount saved. Waiting for the fuel gauge to settle before learning capacity.");
    }

    private void ShowManualFuelFillDialog(IWin32Window owner)
    {
        if (_obdReplayActive || _shutdownStarted)
        {
            return;
        }

        if (_vehicleProfile is null || (_obdSource?.Latest.Connected == true && !_activeProfileForConnection))
        {
            ShowVehicleProfiles(owner);
            if (_vehicleProfile is null || (_obdSource?.Latest.Connected == true && !_activeProfileForConnection))
            {
                return;
            }
        }

        FuelFillEvent fill = _lastDetectedFill
            ?? _fillDetector.SuggestFill(DateTimeOffset.UtcNow, _lastFuelLevelPercent);
        ShowFuelFillDialog(fill, owner, waitForPeak: _lastDetectedFill is null);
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
        => (_options.Consumption.FuelUnit, _vehicleProfile is null ? double.NaN : _fuelTank.CapacityLiters);

    /// <summary>
    ///  Gets the smoothed live fuel flow (L/h), economy (L/100 km at walking speed and above) and its source.
    /// </summary>
    /// <remarks>
    ///  Updated with every connected live snapshot and cleared on disconnect; use
    ///  <see cref="InstantFuelEconomy.Version"/> to detect changes.
    /// </remarks>
    internal InstantFuelEconomy InstantEconomy
        => _instantEconomy;
}
