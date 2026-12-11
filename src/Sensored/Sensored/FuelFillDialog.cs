using System.Globalization;
using WarpToolkit.WinForms.DirectX.Gauges;

namespace Sensored;

/// <summary>
///  Asks the driver how much fuel was filled, in liters or US gallons.
/// </summary>
internal sealed partial class FuelFillDialog : Form
{
    private readonly FuelFillEvent? _fill;
    private D2DFuelUnit _unit = D2DFuelUnit.Liters;

    /// <summary>
    ///  Initializes the dialog for the Designer.
    /// </summary>
    public FuelFillDialog()
    {
        InitializeComponent();
    }

    /// <summary>
    ///  Initializes the dialog for a detected fill.
    /// </summary>
    /// <param name="fill">The detected level change.</param>
    /// <param name="preferredUnit">The gauge unit; gallons stay gallons, everything else uses liters.</param>
    internal FuelFillDialog(FuelFillEvent fill, D2DFuelUnit preferredUnit)
        : this()
    {
        ArgumentNullException.ThrowIfNull(fill);

        _fill = fill;
        _unit = preferredUnit == D2DFuelUnit.UsGallons
            ? D2DFuelUnit.UsGallons
            : D2DFuelUnit.Liters;
        _messageLabel.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"The fuel level rose from {fill.BeforePercent:0}% to {fill.AfterPercent:0}%. How much fuel did you fill? The amount teaches Sensored your tank capacity.");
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
        if (_fill is null)
        {
            return;
        }

        string capacity = FuelTank.TryEstimateCapacity(FilledLiters, _fill, out double liters)
            ? $"{FuelUnits.Format(FuelUnits.FromLiters(liters, _unit))} {FuelUnits.VolumeSymbol(_unit)}"
            : "---";
        _capacityLabel.Text = $"Implied tank capacity: {capacity}";
    }
}
