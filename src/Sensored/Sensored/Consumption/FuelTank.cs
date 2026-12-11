namespace Sensored;

/// <summary>
///  Holds the learned and user-entered tank capacity and converts fuel percentages into liters.
/// </summary>
/// <param name="LearnedLiters">The capacity learned from reported fills, or NaN.</param>
/// <param name="OverrideLiters">The user-entered capacity, or zero/NaN to use the learned value.</param>
internal sealed record FuelTank(double LearnedLiters, double OverrideLiters)
{
    /// <summary>
    ///  Gets the smallest plausible tank capacity in liters.
    /// </summary>
    internal const double MinimumCapacityLiters = 10d;

    /// <summary>
    ///  Gets the largest plausible tank capacity in liters.
    /// </summary>
    internal const double MaximumCapacityLiters = 250d;

    /// <summary>
    ///  Gets an unknown tank.
    /// </summary>
    internal static FuelTank Unknown { get; } = new(double.NaN, 0d);

    /// <summary>
    ///  Gets the capacity used for conversions, preferring the override; NaN when unknown.
    /// </summary>
    internal double CapacityLiters
        => IsPlausible(OverrideLiters)
            ? OverrideLiters
            : IsPlausible(LearnedLiters)
                ? LearnedLiters
                : double.NaN;

    /// <summary>
    ///  Converts a fuel percentage into liters, or NaN when the level or capacity is unknown.
    /// </summary>
    internal double LitersAt(double percent)
        => double.IsFinite(percent)
            ? percent * CapacityLiters / 100d
            : double.NaN;

    /// <summary>
    ///  Estimates the capacity implied by a reported fill amount.
    /// </summary>
    /// <param name="filledLiters">The amount the driver reported.</param>
    /// <param name="fill">The detected level change.</param>
    /// <param name="capacityLiters">The implied capacity when plausible.</param>
    /// <returns><see langword="true"/> when the rise and capacity are plausible.</returns>
    internal static bool TryEstimateCapacity(double filledLiters, FuelFillEvent fill, out double capacityLiters)
    {
        ArgumentNullException.ThrowIfNull(fill);
        capacityLiters = double.NaN;
        if (!double.IsFinite(filledLiters) || filledLiters <= 0d || fill.RisePercent < 1d)
        {
            return false;
        }

        double estimate = filledLiters * 100d / fill.RisePercent;
        if (!IsPlausible(estimate))
        {
            return false;
        }

        capacityLiters = estimate;

        return true;
    }

    /// <summary>
    ///  Folds a reported fill into the learned capacity, averaging with earlier fills.
    /// </summary>
    /// <returns>The updated tank, or this instance when the report is implausible.</returns>
    internal FuelTank LearnFromFill(double filledLiters, FuelFillEvent fill)
    {
        if (!TryEstimateCapacity(filledLiters, fill, out double estimate))
        {
            return this;
        }

        double learned = IsPlausible(LearnedLiters)
            ? (LearnedLiters + estimate) / 2d
            : estimate;

        return this with { LearnedLiters = learned };
    }

    private static bool IsPlausible(double liters)
        => double.IsFinite(liters) && liters is >= MinimumCapacityLiters and <= MaximumCapacityLiters;
}
