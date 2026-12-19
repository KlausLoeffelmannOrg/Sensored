using WarpToolkit.Windows.Bluetooth;

namespace Sensored;

/// <summary>
///  Identifies how an instantaneous fuel flow was obtained.
/// </summary>
internal enum FuelFlowSource
{
    /// <summary>
    ///  No usable data.
    /// </summary>
    None,

    /// <summary>
    ///  The engine is stopped, so the flow is zero.
    /// </summary>
    EngineStopped,

    /// <summary>
    ///  The ECU-reported engine fuel rate (PID 5E or PID 9D).
    /// </summary>
    MeasuredFuelRate,

    /// <summary>
    ///  Mass air flow corrected by the commanded equivalence ratio and/or the fuel trims.
    /// </summary>
    MafLambdaTrim,

    /// <summary>
    ///  Mass air flow with a stoichiometric gasoline mixture and no corrections.
    /// </summary>
    MafStoich,

    /// <summary>
    ///  A deceleration fuel cut; the injectors are off, so the flow is zero.
    /// </summary>
    FuelCut
}

/// <summary>
///  Contains one instantaneous fuel flow estimate.
/// </summary>
/// <param name="LitersPerHour">The fuel flow in L/h, or NaN when unavailable.</param>
/// <param name="Source">The data source that produced the flow.</param>
internal readonly record struct FuelFlowEstimate(
    double LitersPerHour,
    FuelFlowSource Source);

/// <summary>
///  Estimates the instantaneous fuel flow from one consumption sample, learning the idle speed on the way.
/// </summary>
/// <remarks>
///  <para>
///   A reported fuel rate is preferred. Otherwise the flow is derived from mass air flow:
///   <c>fuel g/s = MAF / (14.7 × λ) × (1 + trim / 100)</c>, where λ is the commanded equivalence ratio
///   (PID 44, else 1) and trim is the mean of short plus long term fuel trim over the reporting banks
///   (PIDs 06–09, else 0). A deceleration fuel cut yields zero flow.
///  </para>
///  <para>
///   With PID 03 available, a fuel cut requires its open-loop-for-deceleration bit confirmed by low driver
///   demand. Without PID 03, a conservative heuristic requires an engine speed clearly above idle, a nearly
///   closed commanded throttle and a very low absolute load, all of which must be available.
///  </para>
/// </remarks>
internal sealed class FuelFlowModel
{
    /// <summary>
    ///  Gets the idle speed assumed until an idle speed was learned.
    /// </summary>
    internal const double DefaultIdleRpm = 900d;

    /// <summary>
    ///  Gets the engine speed above idle that the fuel cut heuristic requires.
    /// </summary>
    internal const double FuelCutRpmAboveIdle = 300d;

    /// <summary>
    ///  Gets the commanded throttle, in percent, at or below which the heuristic considers the throttle closed.
    /// </summary>
    internal const double HeuristicClosedThrottlePercent = 3d;

    /// <summary>
    ///  Gets the absolute load, in percent, at or below which the heuristic considers the engine unloaded.
    /// </summary>
    internal const double HeuristicLowAbsoluteLoadPercent = 15d;

    /// <summary>
    ///  Gets the largest combined fuel trim, in percent, applied to the estimate.
    /// </summary>
    internal const double MaximumTrimPercent = 25d;

    private const double EngineRunningRpm = 50d;
    private const double MinimumLambda = 0.5d;
    private const double MaximumLambda = 2d;
    private const double IdleMinimumRpm = 400d;
    private const double IdleMaximumRpm = 1500d;
    private const double IdleMaximumKph = 1d;
    private const double IdleSmoothing = 0.05d;

    /// <summary>
    ///  Gets the learned idle speed, or <see cref="DefaultIdleRpm"/> before any idle sample.
    /// </summary>
    internal double IdleRpm { get; private set; } = DefaultIdleRpm;

    /// <summary>
    ///  Gets whether an idle speed was learned from standstill samples.
    /// </summary>
    internal bool HasLearnedIdle { get; private set; }

    /// <summary>
    ///  Learns the idle speed from <paramref name="sample"/> and estimates its fuel flow.
    /// </summary>
    internal FuelFlowEstimate Observe(ConsumptionSample sample)
    {
        LearnIdle(sample);

        return Estimate(sample, IdleRpm);
    }

    /// <summary>
    ///  Estimates the fuel flow of <paramref name="sample"/> without learning.
    /// </summary>
    /// <param name="sample">The held OBD values; NaN marks unavailable values.</param>
    /// <param name="idleRpm">The idle speed used by the fuel cut heuristic.</param>
    internal static FuelFlowEstimate Estimate(ConsumptionSample sample, double idleRpm)
    {
        if (double.IsFinite(sample.Rpm) && sample.Rpm < EngineRunningRpm)
        {
            return new FuelFlowEstimate(
                LitersPerHour: 0d,
                Source: FuelFlowSource.EngineStopped);
        }

        if (double.IsFinite(sample.FuelRateLitersPerHour))
        {
            return new FuelFlowEstimate(
                LitersPerHour: Math.Max(0d, sample.FuelRateLitersPerHour),
                Source: FuelFlowSource.MeasuredFuelRate);
        }

        if (!double.IsFinite(sample.MassAirFlowGramsPerSecond))
        {
            return new FuelFlowEstimate(
                LitersPerHour: double.NaN,
                Source: FuelFlowSource.None);
        }

        if (IsFuelCut(sample, idleRpm))
        {
            return new FuelFlowEstimate(
                LitersPerHour: 0d,
                Source: FuelFlowSource.FuelCut);
        }

        bool corrected = false;
        double lambda = 1d;
        if (double.IsFinite(sample.CommandedLambda)
            && sample.CommandedLambda is >= MinimumLambda and <= MaximumLambda)
        {
            lambda = sample.CommandedLambda;
            corrected = true;
        }

        double trimPercent = CombinedTrimPercent(sample);
        if (double.IsFinite(trimPercent))
        {
            corrected = true;
        }
        else
        {
            trimPercent = 0d;
        }

        double fuelGramsPerSecond = Math.Max(0d, sample.MassAirFlowGramsPerSecond)
            / (ConsumptionTracker.StoichiometricAirFuelRatio * lambda)
            * (1d + trimPercent / 100d);

        return new FuelFlowEstimate(
            LitersPerHour: fuelGramsPerSecond * 3600d / ConsumptionTracker.FuelDensityGramsPerLiter,
            Source: corrected
                ? FuelFlowSource.MafLambdaTrim
                : FuelFlowSource.MafStoich);
    }

    /// <summary>
    ///  Gets the bank-averaged sum of short and long term fuel trim, clamped, or NaN without trims.
    /// </summary>
    internal static double CombinedTrimPercent(ConsumptionSample sample)
    {
        double bank1 = BankTrim(sample.ShortTermTrimBank1Percent, sample.LongTermTrimBank1Percent);
        double bank2 = BankTrim(sample.ShortTermTrimBank2Percent, sample.LongTermTrimBank2Percent);
        double trim = (double.IsFinite(bank1), double.IsFinite(bank2)) switch
        {
            (true, true) => (bank1 + bank2) / 2d,
            (true, false) => bank1,
            (false, true) => bank2,
            _ => double.NaN
        };

        return double.IsFinite(trim)
            ? Math.Clamp(trim, -MaximumTrimPercent, MaximumTrimPercent)
            : double.NaN;
    }

    private static double BankTrim(double shortTermPercent, double longTermPercent)
        => (double.IsFinite(shortTermPercent), double.IsFinite(longTermPercent)) switch
        {
            (true, true) => shortTermPercent + longTermPercent,
            (true, false) => shortTermPercent,
            (false, true) => longTermPercent,
            _ => double.NaN
        };

    private static bool IsFuelCut(ConsumptionSample sample, double idleRpm)
    {
        if (ObdFuelSystem.GetStatus(sample.FuelSystemStatus) is { } status)
        {
            return ObdFuelSystem.IsDecelerationFuelCut(
                status: status,
                relativePedalPercent: sample.RelativePedalPercent,
                commandedThrottlePercent: sample.CommandedThrottlePercent,
                absoluteLoadPercent: sample.AbsoluteLoadPercent);
        }

        return double.IsFinite(sample.Rpm)
            && double.IsFinite(sample.CommandedThrottlePercent)
            && double.IsFinite(sample.AbsoluteLoadPercent)
            && sample.Rpm >= idleRpm + FuelCutRpmAboveIdle
            && sample.CommandedThrottlePercent <= HeuristicClosedThrottlePercent
            && sample.AbsoluteLoadPercent <= HeuristicLowAbsoluteLoadPercent;
    }

    private void LearnIdle(ConsumptionSample sample)
    {
        if (!double.IsFinite(sample.SpeedKph)
            || !double.IsFinite(sample.Rpm)
            || sample.SpeedKph >= IdleMaximumKph
            || sample.Rpm is < IdleMinimumRpm or >= IdleMaximumRpm)
        {
            return;
        }

        IdleRpm = HasLearnedIdle
            ? IdleRpm + (sample.Rpm - IdleRpm) * IdleSmoothing
            : sample.Rpm;
        HasLearnedIdle = true;
    }
}
