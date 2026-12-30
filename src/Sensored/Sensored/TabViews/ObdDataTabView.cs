using System.Diagnostics;
using WarpToolkit.WinForms.DirectX.Controls;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored.TabViews;

/// <summary>
///  Shows the remaining standard OBD2 values, verified manufacturer-specific values (Ford transmission
///  and cylinder head temperature, engaged gear) and the GPS-derived lateral acceleration, as
///  decimal-aligned animated values like the telemetry tab.
/// </summary>
internal sealed partial class ObdDataTabView : UserControl
{
    /// <summary>
    ///  Gets how long a value stays visible after its last update; slow PIDs refresh every few seconds.
    /// </summary>
    internal const double MaximumValueAgeSeconds = 10d;

    private static readonly TimeSpan s_presentInterval = TimeSpan.FromMilliseconds(100);
    private readonly bool _initialized;
    private long _lastPresent;

    /// <summary>
    ///  Initializes a new instance of the <see cref="ObdDataTabView"/> class.
    /// </summary>
    public ObdDataTabView()
    {
        InitializeComponent();
        Clear();
        _initialized = true;
    }

    /// <summary>
    ///  Presents the latest OBD2 snapshot; calls are throttled to the label animation cadence.
    /// </summary>
    /// <param name="snapshot">The OBD2 snapshot.</param>
    /// <param name="now">The time used to decide whether values are fresh.</param>
    /// <param name="lateralAccelerationG">The GPS-course-derived lateral acceleration, or NaN.</param>
    internal void Present(ObdTelemetrySnapshot snapshot, DateTimeOffset now, double lateralAccelerationG)
    {
        if (_lastPresent != 0 && Stopwatch.GetElapsedTime(_lastPresent) < s_presentInterval)
        {
            return;
        }

        _lastPresent = Stopwatch.GetTimestamp();
        ObdReadings readings = snapshot.Readings;
        _rpmLabel.Value = Read(readings.Rpm);
        _engineLoadLabel.Value = Read(readings.EngineLoad);
        _absoluteLoadLabel.Value = Read(readings.AbsoluteLoad);
        _coolantLabel.Value = Read(readings.CoolantTemperature);
        _commandedThrottleLabel.Value = Read(readings.CommandedThrottle);
        _throttleLabel.Value = Read(readings.ActualThrottle);
        _pedalLabel.Value = Read(readings.AcceleratorPedalD);
        _relativePedalLabel.Value = Read(readings.RelativeAcceleratorPedal);
        _fuelLevelLabel.Value = Read(readings.FuelLevel);
        _fuelRateLabel.Value = Read(readings.FuelRate);
        _fuelMassRateLabel.Value = Read(readings.EngineFuelMassRate);
        _massAirFlowLabel.Value = Read(readings.MassAirFlow);
        _lambdaLabel.Value = Read(readings.CommandedEquivalenceRatio);
        _shortTrim1Label.Value = Read(readings.ShortTermFuelTrimBank1);
        _longTrim1Label.Value = Read(readings.LongTermFuelTrimBank1);
        _shortTrim2Label.Value = Read(readings.ShortTermFuelTrimBank2);
        _longTrim2Label.Value = Read(readings.LongTermFuelTrimBank2);
        _obdSpeedLabel.Value = Read(readings.Speed);
        _moduleVoltageLabel.Value = Read(readings.Voltage);
        _hybridBatteryLabel.Value = Read(readings.Battery);
        _ambientLabel.Value = Read(readings.AmbientTemperature);
        _lateralLabel.Value = lateralAccelerationG;
        _transmissionTemperatureLabel.Value = Read(readings.TransmissionFluidTemperature);
        _cylinderHeadLabel.Value = Read(readings.CylinderHeadTemperature);
        _gearLabel.Value = Read(readings.TransmissionGear);

        string status = snapshot.Vehicle?.Vin is { } vin
            ? $"{snapshot.Status} · VIN {vin}"
            : snapshot.Status;
        if (!string.Equals(_obdStatusLabel.Text, status, StringComparison.Ordinal))
        {
            _obdStatusLabel.Text = status;
        }

        double Read(ObdMetric metric)
            => ObdTelemetryView.ReadMetric(metric, snapshot.Connected, now, MaximumValueAgeSeconds);
    }

    /// <summary>
    ///  Applies the font used by the values without taking ownership of it.
    /// </summary>
    internal void ApplyTelemetryFont(Font font)
    {
        ArgumentNullException.ThrowIfNull(font);

        Font = font;
    }

    /// <summary>
    ///  Marks every value unavailable.
    /// </summary>
    internal void Clear()
    {
        foreach (AnimatedValueLabel label in EnumerateValueLabels())
        {
            label.Value = double.NaN;
        }

        _lastPresent = 0;
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);

        if (!_initialized)
        {
            return;
        }

        using var suspension = this.SuspendPainting(LayoutSuspendTraversal.TargetAndDescendants);
        foreach (AnimatedValueLabel label in EnumerateValueLabels())
        {
            label.Font = Font;
        }

        _obdStatusLabel.Font = Font;
    }

    private IEnumerable<AnimatedValueLabel> EnumerateValueLabels()
    {
        yield return _rpmLabel;
        yield return _engineLoadLabel;
        yield return _absoluteLoadLabel;
        yield return _coolantLabel;
        yield return _commandedThrottleLabel;
        yield return _throttleLabel;
        yield return _pedalLabel;
        yield return _relativePedalLabel;
        yield return _fuelLevelLabel;
        yield return _fuelRateLabel;
        yield return _fuelMassRateLabel;
        yield return _massAirFlowLabel;
        yield return _lambdaLabel;
        yield return _shortTrim1Label;
        yield return _longTrim1Label;
        yield return _shortTrim2Label;
        yield return _longTrim2Label;
        yield return _obdSpeedLabel;
        yield return _moduleVoltageLabel;
        yield return _hybridBatteryLabel;
        yield return _ambientLabel;
        yield return _lateralLabel;
        yield return _transmissionTemperatureLabel;
        yield return _cylinderHeadLabel;
        yield return _gearLabel;
    }
}
