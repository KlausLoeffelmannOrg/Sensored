using WarpToolkit.WinForms.DirectX.Gauges;

namespace Sensored;

/// <summary>
///  Asks the driver how much fuel was filled, in liters or US gallons.
/// </summary>
internal sealed partial class FuelFillDialog : Form
{
    private readonly UiSupport.DialogLayout _dialogLayout;
    private readonly FuelFillEvent? _fill;
    private D2DFuelUnit _unit = D2DFuelUnit.Liters;

    /// <summary>
    ///  Initializes the dialog for the Designer.
    /// </summary>
    public FuelFillDialog()
    {
        InitializeComponent();
        _dialogLayout = UiSupport.DialogLayout.Attach(this, _layout, _footerPanel, sizeToContent: true);
    }

    /// <summary>
    ///  Initializes the dialog for a detected fill.
    /// </summary>
    /// <param name="fill">The detected level change.</param>
    /// <param name="preferredUnit">The gauge unit; gallons stay gallons, everything else uses liters.</param>
    internal FuelFillDialog(
        FuelFillEvent fill,
        D2DFuelUnit preferredUnit,
        bool waitForPeak = false,
        double filledLiters = double.NaN)
        : this()
    {
        ArgumentNullException.ThrowIfNull(fill);

        _fill = fill;
        _unit = preferredUnit == D2DFuelUnit.UsGallons
            ? D2DFuelUnit.UsGallons
            : D2DFuelUnit.Liters;
        _messageLabel.Text = "Report the filled amount and check the\nstarting level, peak and date.\n"
            + "A partial fill is fine; do not assume 100%.\n"
            + "The amount teaches Sensored your tank capacity.";
        _beforeUpDown.Value = (decimal)Math.Clamp(fill.BeforePercent, 0d, 100d);
        _afterUpDown.Value = (decimal)Math.Clamp(fill.AfterPercent, 0d, 100d);
        _startedAtPicker.Value = (fill.StartedAt ?? fill.DetectedAt).LocalDateTime;
        _waitForPeakCheckBox.Checked = waitForPeak;
        if (double.IsFinite(filledLiters) && filledLiters > 0d)
        {
            _amountUpDown.Value = Math.Clamp(
                (decimal)FuelUnits.FromLiters(filledLiters, _unit),
                _amountUpDown.Minimum,
                _amountUpDown.Maximum);
        }

        ApplyUnit();
    }

    /// <summary>
    ///  Gets the reported amount in liters, or NaN when none was entered.
    /// </summary>
    internal double FilledLiters
        => _amountUpDown.Value > 0m
            ? FuelUnits.ToLiters((double)_amountUpDown.Value, _unit)
            : double.NaN;

    /// <summary>
    ///  Gets the unit the driver used for the amount.
    /// </summary>
    internal D2DFuelUnit Unit
        => _unit;

    /// <summary>
    ///  Gets whether the amount should be saved now and capacity learning deferred until the gauge settles.
    /// </summary>
    internal bool WaitForPeak
        => _waitForPeakCheckBox.Checked;

    /// <summary>
    ///  Gets the observed fill with the driver's corrected levels and local start time.
    /// </summary>
    internal FuelFillEvent GetFill()
        => new(
            _fill?.DetectedAt ?? DateTimeOffset.UtcNow,
            (double)_beforeUpDown.Value,
            (double)_afterUpDown.Value)
        {
            StartedAt = new DateTimeOffset(_startedAtPicker.Value)
        };

    /// <inheritdoc/>
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Rectangle workingArea = Screen.FromControl(this).WorkingArea;
        MaximumSize = workingArea.Size;
    }

    private void OnUnitButtonClick(object? sender, EventArgs e)
    {
        double liters = FilledLiters;
        _unit = _unit == D2DFuelUnit.Liters
            ? D2DFuelUnit.UsGallons
            : D2DFuelUnit.Liters;
        if (double.IsFinite(liters))
        {
            _amountUpDown.Value = Math.Clamp(
                Math.Round((decimal)FuelUnits.FromLiters(liters, _unit), 1),
                _amountUpDown.Minimum,
                _amountUpDown.Maximum);
        }

        ApplyUnit();
    }

    private void OnAmountChanged(object? sender, EventArgs e)
        => UpdateCapacity();

    private void ApplyUnit()
    {
        _unitButton.Text = FuelUnits.VolumeSymbol(_unit);
        _unitButton.AccessibleDescription = _unit == D2DFuelUnit.UsGallons
            ? "US gallons; click to switch to liters"
            : "Liters; click to switch to US gallons";
        UpdateCapacity();
    }

    private void UpdateCapacity()
    {
        _afterUpDown.Enabled = !WaitForPeak;
        if (WaitForPeak)
        {
            _capacityLabel.Text = "The amount and starting level will be saved now.\n"
                + "Capacity will be learned when the fuel gauge settles.";
            _okButton.Enabled = double.IsFinite(FilledLiters);

            return;
        }

        bool plausible = FuelTank.TryEstimateCapacity(FilledLiters, GetFill(), out double liters);
        if (plausible)
        {
            string capacity = $"{FuelUnits.Format(FuelUnits.FromLiters(liters, _unit))} {FuelUnits.VolumeSymbol(_unit)}";
            _capacityLabel.Text = $"Implied tank capacity: {capacity}";
        }
        else if (!double.IsFinite(FilledLiters))
        {
            _capacityLabel.Text = "Enter the amount of fuel filled.";
        }
        else if (_afterUpDown.Value <= _beforeUpDown.Value)
        {
            _capacityLabel.Text = "The peak level must be above the starting level.";
        }
        else
        {
            _capacityLabel.Text = $"The amount and level rise must imply a tank of {FuelTank.MinimumCapacityLiters}-{FuelTank.MaximumCapacityLiters} L.";
        }

        _okButton.Enabled = plausible;
    }
}
