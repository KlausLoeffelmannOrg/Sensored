using WarpToolkit.Sensors.Fusion.Internal;

namespace Sensored;

/// <summary>
///  An empirical bound on gyro drift, not an absolute gravity or mounting calibration.
/// </summary>
internal sealed record LearnedGravityModel(
    bool Applicable, double RateErrorRadiansPerSecond, double BaselineRateErrorRadiansPerSecond,
    int ClosureLegs, int Recordings, double Quantile95RadiansPerSecond,
    double BaselineHoldSeconds, double LearnedHoldSeconds, string Reason);

/// <summary>
///  Estimates a conservative rate bound from the error at the end of independently stopped legs.
/// </summary>
internal static class GravityDriftModel
{
    internal const double MinimumLegSeconds = 10;
    internal const double MaximumLegSeconds = 600;
    internal const double MinimumRateError = 0.0003;
    internal const double BaselineRateError = 0.003;

    internal static LearnedGravityModel Aggregate(IEnumerable<GravityClosure> closures, int recordings)
    {
        double[] rates =
        [
            .. closures
                .Where(static closure => closure.DurationSeconds is >= MinimumLegSeconds and <= MaximumLegSeconds
                    && closure.AngleDegrees is >= 0 and <= 180)
                .Select(static closure => Math.Max(0, closure.AngleDegrees - 1)
                    / (FusionMath.RadiansToDegrees * closure.DurationSeconds))
                .Order()
        ];
        double quantile = 0;
        if (rates.Length > 0)
        {
            double index = (rates.Length - 1) * 0.95;
            int lower = (int)index;
            int upper = (int)Math.Ceiling(index);
            quantile = rates[lower] + (rates[upper] - rates[lower]) * (index - lower);
        }

        bool sufficient = rates.Length >= 20 && recordings >= 2;
        double rate = sufficient
            ? Math.Clamp(quantile * (1 + 2 / Math.Sqrt(rates.Length)), MinimumRateError, BaselineRateError)
            : BaselineRateError;
        bool applicable = rate < BaselineRateError;
        string reason = !sufficient
            ? "insufficient-stop-closure-evidence"
            : applicable
                ? "validated-stop-closure-drift-bound"
                : "closure-drift-not-better-than-baseline";

        return new(
            applicable, rate, BaselineRateError, rates.Length, recordings, quantile,
            HoldSeconds(BaselineRateError), HoldSeconds(rate), reason);
    }

    internal static double HoldSeconds(double rateErrorRadiansPerSecond)
        => 4 / (rateErrorRadiansPerSecond * FusionMath.RadiansToDegrees);
}
