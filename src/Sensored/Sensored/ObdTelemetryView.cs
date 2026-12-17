using WarpToolkit.WinForms.DirectX.Gauges;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored;

/// <summary>Composes the three compact OBD instruments beneath the speedometer.</summary>
public sealed partial class ObdTelemetryView : UserControl
{
    /// <summary>Creates instruments without starting vehicle acquisition.</summary>
    public ObdTelemetryView()
    {
        InitializeComponent();
        AutoScroll = false;
        _gauges.MouseDoubleClick += OnGaugesDoubleClick;
    }

    internal event Action<int>? RpmScaleChanged;

    /// <summary>
    ///  Raised when the fuel instrument is double-clicked to cycle % → gal → L.
    /// </summary>
    internal event Action? FuelUnitCycleRequested;

    private void OnGaugesDoubleClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left
            && ReferenceEquals(_gauges.InstrumentAt(e.Location), _gauges.FuelAndBattery))
        {
            FuelUnitCycleRequested?.Invoke();
        }
    }

    private void OnRpmScaleCommand(object? sender, EventArgs e)
    {
        if (sender is ToolStripItem { Tag: int maximum })
        {
            RpmScaleChanged?.Invoke(maximum);
        }
    }

    /// <summary>
    ///  Presents the latest OBD2 readings.
    /// </summary>
    /// <param name="outageHold">
    ///  How long slow-changing coolant, fuel and battery values remain visible beyond their
    ///  normal age limit while an established OBD2 connection is reconnecting.
    /// </param>
    internal void Present(
        ObdTelemetrySnapshot snapshot,
        DateTimeOffset now,
        int maximumRpm,
        D2DFuelUnit fuelUnit = D2DFuelUnit.Percent,
        double fuelCapacityLiters = double.NaN,
        TimeSpan outageHold = default)
    {
        bool holding = !snapshot.Connected
            && snapshot.Enabled
            && snapshot.HasConnected
            && outageHold > TimeSpan.Zero;
        bool slowAvailable = snapshot.Connected || holding;
        double slowAgeSeconds = 5d + (holding ? outageHold.TotalSeconds : 0d);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumRpm, 1000);
        _gauges.FuelAndBattery.FuelUnit = fuelUnit;
        _gauges.FuelAndBattery.FuelCapacityLiters = fuelCapacityLiters;
        _gauges.Rpm.Maximum = maximumRpm;
        _gauges.Rpm.Value = ReadMetric(snapshot.Readings.Rpm, snapshot.Connected, now, 3d);
        _gauges.Rpm.SecondaryValue = ReadMetric(
            snapshot.Readings.CommandedThrottle, snapshot.Connected, now, 3d);
        _gauges.Rpm.TertiaryValue = ReadMetric(
            snapshot.Readings.ActualThrottle, snapshot.Connected, now, 3d);
        _gauges.Temperature.Value = ReadMetric(
            snapshot.Readings.CoolantTemperature, slowAvailable, now, slowAgeSeconds);
        _gauges.FuelAndBattery.Value = ReadMetric(
            snapshot.Readings.FuelLevel, slowAvailable, now, slowAgeSeconds);
        _gauges.FuelAndBattery.BatteryValue = ReadMetric(
            snapshot.Readings.Battery, slowAvailable, now, slowAgeSeconds);
        string description = $"{_gauges.Rpm.Readout}; {_gauges.Temperature.Readout}; fuel/battery {_gauges.FuelAndBattery.Readout}";
        if (_gauges.AccessibleDescription != description)
        {
            _gauges.AccessibleDescription = description;
        }
        foreach (ToolStripMenuItem item in _rpmMenu.Items.OfType<ToolStripMenuItem>())
        {
            item.Checked = item.Tag is int scale && scale == maximumRpm;
        }
    }

    /// <inheritdoc/>
    public override Size GetPreferredSize(Size proposedSize)
    {
        Size instrument = _gauges?.GetPreferredSize(proposedSize) ?? base.GetPreferredSize(proposedSize);

        return new(instrument.Width + Padding.Horizontal + 6, instrument.Height + Padding.Vertical + 6);
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        PerformLayout();
    }

    internal static double ReadMetric(
        ObdMetric metric, bool connected, DateTimeOffset now, double maximumAgeSeconds)
        => connected && metric is { Status: ObdReadingStatus.Valid, Value: { } value, Timestamp: { } time }
            && double.IsFinite(value) && now >= time
            && now - time <= TimeSpan.FromSeconds(maximumAgeSeconds) ? value : double.NaN;
}
