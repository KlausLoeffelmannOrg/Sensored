using WarpToolkit.WinForms.DirectX.Gauges;

namespace Sensored.TabViews;

/// <summary>
///  Shows the session's fuel use, economy, driving style and battery operation with a block histogram.
/// </summary>
public partial class ConsumptionTabView : UserControl
{
    private const int FuelInTankRow = 0;
    private const int TankCapacityRow = 1;
    private const int FuelUsedRow = 2;
    private const int DistanceRow = 3;
    private const int EconomyRow = 4;
    private const int SportinessRow = 5;
    private const int BatteryDriveRow = 6;
    private const int SourceRow = 7;

    /// <summary>
    ///  Initializes a new instance of the <see cref="ConsumptionTabView"/> class.
    /// </summary>
    public ConsumptionTabView()
    {
        InitializeComponent();

        string[] captions =
        [
            "Fuel in tank",
            "Tank capacity",
            "Fuel used (session)",
            "Distance (session)",
            "Economy (session)",
            "Sportiness (avg throttle)",
            "Battery-only driving",
            "Fuel data source",
            "Car profile",
            "VIN",
            "Shared fuel folder"
        ];

        foreach (string caption in captions)
        {
            _summaryGrid.Rows.Add(
                caption, 
                "---", 
                string.Empty);
        }
    }

    /// <summary>
    ///  Shows the car receiving fuel data, or clears stale readings when no car is selected.
    /// </summary>
    internal void PresentProfile(VehicleProfile? profile, string? folder)
    {
        if (profile is null)
        {
            for (int row = 0; row <= SourceRow; row++)
            {
                SetRow(row, "---", string.Empty);
            }
        }

        SetRow(8, profile is null ? "Choose a car in Options > Fuel" : $"{profile.Name} ({profile.Manufacturer} {profile.Model})", string.Empty);
        SetRow(9, profile?.Vin ?? "Not available", string.Empty);
        SetRow(10, folder ?? "Choose a OneDrive folder in Options > Fuel", string.Empty);
    }

    /// <summary>
    ///  Gets the displayed value of a summary row, for tests and accessibility checks.
    /// </summary>
    internal string SummaryValue(int row)
        => (string)_summaryGrid.Rows[row]
            .Cells[1]
            .Value!;

    /// <summary>
    ///  Gets the number of histogram blocks.
    /// </summary>
    internal int HistogramBlockCount
        => _histogram?.BlockCount ?? 0;

    /// <summary>
    ///  Presents the session totals and the block histogram.
    /// </summary>
    /// <param name="blocks">The session blocks, oldest first.</param>
    /// <param name="session">The whole-session aggregate, or <see langword="null"/> without data.</param>
    /// <param name="fuelLevelPercent">The current fuel level, or NaN.</param>
    /// <param name="tank">The tank capacity model.</param>
    /// <param name="unit">The fuel unit selected on the gauge.</param>
    /// <param name="blockMinutes">The block length in minutes.</param>
    internal void Present(
        IReadOnlyList<ConsumptionBlock> blocks,
        ConsumptionBlock? session,
        double fuelLevelPercent,
        FuelTank tank,
        D2DFuelUnit unit,
        int blockMinutes)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(tank);

        bool imperial = unit == D2DFuelUnit.UsGallons;
        string volumeUnit = FuelUnits.VolumeSymbol(unit);

        if (unit == D2DFuelUnit.Percent)
        {
            SetRow(
                FuelInTankRow, 
                FuelUnits.Format(fuelLevelPercent), 
                "%");
        }
        else
        {
            SetRow(
                row: FuelInTankRow,
                value: FuelUnits.Format(
                    FuelUnits.FromLiters(
                        tank.LitersAt(fuelLevelPercent), 
                    unit)),
                unit: volumeUnit);
        }

        SetRow(TankCapacityRow, FuelUnits.Format(FuelUnits.FromLiters(tank.CapacityLiters, unit)), volumeUnit);

        double liters = session?.Liters 
            ?? double.NaN;

        double kilometers = session?.Kilometers ?? double.NaN;

        SetRow(
            FuelUsedRow, 
            FuelUnits.Format(FuelUnits.FromLiters(liters, unit)), 
            volumeUnit);

        SetRow(
            DistanceRow,
            FuelUnits.Format(imperial 
                ? kilometers / FuelUnits.KilometersPerMile 
                : kilometers),
            imperial 
                ? "mi" 
                : "km");

        SetRow(EconomyRow, FuelUnits.Format(session?.Economy(unit) ?? double.NaN), FuelUnits.EconomySymbol(unit));
        SetRow(SportinessRow, FuelUnits.Format(session?.SportinessPercent ?? double.NaN), "%");

        SetRow(
            BatteryDriveRow,
            FuelUnits.Format(session?.PureBatteryTime.TotalMinutes ?? double.NaN),
            "min");

        SetRow(SourceRow, Describe(session?.Source ?? ConsumptionSource.None), string.Empty);
        _histogram?.SetBlocks(blocks, unit == D2DFuelUnit.Percent ? D2DFuelUnit.Liters : unit, blockMinutes);
    }

    private void SetRow(int row, string value, string unit)
    {
        DataGridViewCellCollection cells = _summaryGrid.Rows[row].Cells;

        if (!Equals(cells[1].Value, value))
        {
            cells[1].Value = value;
        }

        if (!Equals(cells[2].Value, unit))
        {
            cells[2].Value = unit;
        }
    }

    private static string Describe(ConsumptionSource source)
        => source switch
        {
            ConsumptionSource.FuelRate => "Fuel rate",
            ConsumptionSource.AirFlow => "Air flow",
            ConsumptionSource.FuelLevel => "Fuel level",
            ConsumptionSource.Battery => "Engine off",
            _ => "---"
        };
}
