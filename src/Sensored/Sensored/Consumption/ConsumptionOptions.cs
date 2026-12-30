using WarpToolkit.WinForms.DirectX.Gauges;

namespace Sensored;

/// <summary>
///  Stores the fuel display, fill detection and consumption histogram preferences.
/// </summary>
internal sealed record ConsumptionOptions
{
    /// <summary>
    ///  Gets the smallest selectable histogram block length in minutes.
    /// </summary>
    internal const int MinimumBlockMinutes = 1;

    /// <summary>
    ///  Gets the largest selectable histogram block length in minutes.
    /// </summary>
    internal const int MaximumBlockMinutes = 30;

    /// <summary>
    ///  Gets the unit shown by the instrument fuel readout; double-clicking the gauge cycles it.
    /// </summary>
    internal D2DFuelUnit FuelUnit { get; init; } = D2DFuelUnit.Percent;

    /// <summary>
    ///  Gets the histogram block length in minutes.
    /// </summary>
    internal int BlockMinutes { get; init; } = 5;

    /// <summary>
    ///  Gets the fuel-level rise in percentage points that suggests a tank fill.
    /// </summary>
    internal double FillThresholdPercent { get; init; } = FuelFillDetector.DefaultThresholdPercent;

    /// <summary>
    ///  Gets how long the level must stop rising before the fill is considered complete.
    /// </summary>
    internal int FillSettleSeconds { get; init; } = (int)FuelFillDetector.DefaultSettleTime.TotalSeconds;

    /// <summary>
    ///  Gets the user-entered tank capacity in liters, or zero to use the learned capacity.
    /// </summary>
    internal double TankCapacityOverrideLiters { get; init; }

    /// <summary>
    ///  Gets the smallest selectable trip continuation window in minutes.
    /// </summary>
    internal const int MinimumContinuationMinutes = 1;

    /// <summary>
    ///  Gets the largest selectable trip continuation window in minutes.
    /// </summary>
    internal const int MaximumContinuationMinutes = 999;

    /// <summary>
    ///  Gets whether a VIN read from the car selects that car's profile without asking.
    /// </summary>
    internal bool AutoSelectProfileByVin { get; init; } = true;

    /// <summary>
    ///  Gets how long after its last use a VIN-identified car continues its previous trip,
    ///  provided no other VIN was used meanwhile.
    /// </summary>
    internal int TripContinuationMinutes { get; init; } = 30;

    /// <summary>
    ///  Gets a one-time, non-persisted request to discard the learned tank capacity.
    /// </summary>
    internal bool ForgetLearnedCapacity { get; init; }
}
